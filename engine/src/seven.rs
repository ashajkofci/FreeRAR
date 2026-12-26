use crate::Result;
use rayon::prelude::*;
use serde_json::Value;
use sevenz_rust2::{
    encoder_options::Lzma2Options, prepare_block, ArchiveEntry, ArchiveWriter,
    EncoderConfiguration, PreparedBlock, SourceReader,
};
use std::fs::{self, File};
use std::io::{self, BufReader, Cursor, Read, Write};
use std::os::windows::fs::{MetadataExt, OpenOptionsExt};
use std::path::Path;
use std::sync::Arc;

const BLOCK: u64 = 2 << 20;
type Item<'a> = (ArchiveEntry, &'a Path);

// The managed reader owns names, selection, paths, size and CRC checks.
// Decline unsupported methods before returning any bytes to the caller.
pub(super) fn stream(path: &Path) -> Result<()> {
    use sevenz_rust2::{ArchiveReader, EncoderMethod, Password};
    let source = BufReader::new(File::open(path)?);
    let mut reader =
        match ArchiveReader::new_with_memory_limit(source, Password::empty(), 256 * 1024) {
            Ok(reader)
                if reader.archive().blocks.iter().all(|block| {
                    block.coders.len() == 1
                        && block.coders[0].encoder_method_id() == EncoderMethod::ID_LZMA2
                }) =>
            {
                reader
            }
            _ => {
                io::stdout().write_all(&[0])?;
                return Ok(());
            }
        };
    io::stdout().write_all(&[1])?;
    let mut buffer = vec![0; 128 * 1024];
    reader.for_each_entries(|entry, input| {
        if entry.size != 0 {
            let mut out = io::stdout().lock();
            out.write_all(&(entry.name.len() as u32).to_le_bytes())?;
            out.write_all(entry.name.as_bytes())?;
            drop(out);
            let mut payload = crate::Payload;
            loop {
                let n = input.read(&mut buffer)?;
                if n == 0 {
                    break;
                }
                payload.write_all(&buffer[..n])?;
            }
            payload.flush()?;
        }
        Ok(true)
    })?;
    Ok(())
}

fn open(path: &Path, size: u64) -> io::Result<File> {
    let file = File::options()
        .read(true)
        .share_mode(1)
        .custom_flags(0x00200000) // FILE_FLAG_OPEN_REPARSE_POINT
        .open(path)?;
    let meta = file.metadata()?;
    if meta.len() != size || meta.file_attributes() & 0x400 != 0 {
        return Err(io::Error::other("Source changed during compression"));
    }
    Ok(file)
}

fn compress(
    items: &[Item],
    methods: &Arc<Vec<EncoderConfiguration>>,
) -> std::result::Result<PreparedBlock, sevenz_rust2::Error> {
    let mut entries = Vec::with_capacity(items.len());
    let mut inputs = Vec::with_capacity(items.len());
    for (entry, path) in items {
        let mut data = vec![0; entry.size as usize];
        if entry.has_stream {
            open(path, entry.size)?.read_exact(&mut data)?;
        }
        entries.push(entry.clone());
        inputs.push(SourceReader::new(Cursor::new(data)));
    }
    prepare_block(methods.clone(), entries, inputs)
}

// Keep the order of the validated manifest. Small solid blocks compress on
// independent workers. A large member streams through the LZMA2 chunk encoder.
pub(super) fn create(request: &Value, output: &Path, threads: usize) -> Result<()> {
    let level = request["level"].as_u64().ok_or("Missing level")? as u32;
    let dictionary = if level < 5 {
        1 << 18
    } else if level < 8 {
        1 << 20
    } else {
        1 << 23
    };
    // High presets allocate larger dictionaries and work buffers per worker.
    let threads = if level >= 8 { threads.min(2) } else { threads };
    let mut single = Lzma2Options::from_level(level);
    single.set_dictionary_size(dictionary);
    let methods = Arc::new(vec![EncoderConfiguration::from(single)]);
    let mut multi = Lzma2Options::from_level_mt(level, threads as u32, 4 << 20);
    multi.set_dictionary_size(dictionary);
    let out = File::create_new(output)?;
    let mut writer = ArchiveWriter::new(out)?;
    writer.set_content_methods(vec![multi.into()]);

    let mut items = Vec::new();
    for item in request["entries"].as_array().ok_or("Missing entries")? {
        let path = Path::new(item[0].as_str().ok_or("Missing path")?);
        let key = item[1].as_str().ok_or("Missing key")?;
        let meta = fs::symlink_metadata(path)?;
        let directory = item[2] == "D";
        if meta.file_attributes() & 0x400 != 0 || directory != meta.is_dir() {
            return Err("Source type changed during compression".into());
        }
        let mut entry = if directory {
            ArchiveEntry::new_directory(key)
        } else {
            ArchiveEntry::new_file(key)
        };
        entry.size = if directory { 0 } else { meta.len() };
        entry.has_stream = entry.size != 0;
        entry.last_modified_date = meta
            .modified()?
            .try_into()
            .map_err(|_| "Invalid source modification time")?;
        entry.has_last_modified_date = true;
        items.push((entry, path));
    }

    let mut pos = 0;
    while pos < items.len() {
        let (entry, path) = &items[pos];
        println!("{}", entry.name);
        if !entry.has_stream {
            writer.push_archive_entry::<File>(entry.clone(), None)?;
            pos += 1;
        } else if entry.size > BLOCK {
            let file = open(path, entry.size)?;
            writer.push_archive_entry(entry.clone(), Some(BufReader::new(file)))?;
            pos += 1;
        } else {
            let mut groups = Vec::new();
            while groups.len() < threads && pos < items.len() && items[pos].0.size <= BLOCK {
                let start = pos;
                let mut size = 0;
                while pos < items.len() && pos - start < 256 && items[pos].0.size <= BLOCK - size {
                    size += items[pos].0.size;
                    pos += 1;
                }
                if size == 0 {
                    pos = start;
                    break;
                }
                groups.push(&items[start..pos]);
            }
            let blocks: Vec<_> = groups.par_iter().map(|g| compress(g, &methods)).collect();
            for block in blocks {
                writer.push_prepared_block(block?)?;
            }
        }
    }
    writer.finish()?;
    Ok(())
}
