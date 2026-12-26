use crate::Result;
use crc32fast::Hasher;
use flate2::{Compress, Compression, FlushCompress, Status};
use rayon::prelude::*;
use serde_json::Value;
use std::fs::File;
use std::io::{self, Read, Write};
use std::path::Path;

const CHUNK: usize = 2 << 20;

// Each worker starts with an empty dictionary. Sync ends a nonfinal chunk at
// a byte boundary, so the next raw DEFLATE block can follow it directly.
fn block(data: &[u8], level: u32, last: bool) -> io::Result<(Vec<u8>, Hasher)> {
    let mut encoder = Compress::new(Compression::new(level), false);
    let mut bytes = vec![0; data.len() + data.len() / 8 + 256];
    let flush = if last {
        FlushCompress::Finish
    } else {
        FlushCompress::Sync
    };
    let status = encoder.compress(data, &mut bytes, flush)?;
    if encoder.total_in() != data.len() as u64
        || encoder.total_out() >= bytes.len() as u64
        || (status == Status::StreamEnd) != last
    {
        return Err(io::Error::other("Incomplete DEFLATE block"));
    }
    bytes.truncate(encoder.total_out() as usize);
    let mut crc = Hasher::new();
    crc.update(data);
    Ok((bytes, crc))
}

pub(super) fn create(request: &Value, output: &Path, threads: usize) -> Result<()> {
    let mut file = File::open(request["source"].as_str().ok_or("Missing source")?)?;
    let mut remaining = file.metadata()?.len();
    let level = request["level"]
        .as_u64()
        .filter(|n| *n <= 9)
        .ok_or("Invalid level")? as u32;
    let mut out = File::create_new(output)?;
    let mut crc = Hasher::new();
    let mut buffer = vec![0; CHUNK * threads];
    while remaining > 0 {
        let n = remaining.min(buffer.len() as u64) as usize;
        file.read_exact(&mut buffer[..n])?;
        remaining -= n as u64;
        let blocks: Vec<_> = buffer[..n]
            .par_chunks(CHUNK)
            .enumerate()
            .map(|(i, part)| block(part, level, remaining == 0 && i * CHUNK + part.len() == n))
            .collect();
        for part in blocks {
            let (bytes, hash) = part?;
            out.write_all(&bytes)?;
            crc.combine(&hash);
        }
    }
    println!("{}", crc.finalize());
    Ok(())
}
