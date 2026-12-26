//! Private, one-operation worker. Passwords and paths arrive on stdin, never in argv.
use rars::{ArchiveReadOptions, ArchiveReader, ArchiveVersion, Builder, WriterResources};
use serde_json::{json, Value};
use std::error::Error;
use std::io::{self, Read, Write};
use std::path::Path;

mod deflate;
mod seven;

type Result<T> = std::result::Result<T, Box<dyn Error>>;

fn create(request: &Value, output: &Path, password: Option<&[u8]>) -> Result<()> {
    let cfg = &request["options"];
    let volume = cfg["VolumeBytes"].as_u64().filter(|v| *v > 0);
    let level = request["level"]
        .as_u64()
        .ok_or("Missing compression level")?;
    let mut builder = Builder::new(ArchiveVersion::Rar50)
        .compression_level(Some(level.try_into()?))
        .solid(cfg["Solid"] == true)
        .password(password.map(<[u8]>::to_vec))
        .header_encryption(cfg["HideNames"] == true)
        .quick_open(cfg["QuickOpen"] == true)
        .blake2sp(cfg["StrongHash"] == true)
        .comment(
            cfg["Comment"]
                .as_str()
                .filter(|s| !s.is_empty())
                .map(|s| s.as_bytes().to_vec()),
        )
        .dictionary_size(cfg["Dictionary"].as_u64().filter(|v| *v > 0))
        .recovery_percent(cfg["Recovery"].as_u64().filter(|v| *v > 0))
        .volume_size(volume.map(|n| n as usize));
    for item in request["inputs"].as_array().ok_or("Missing inputs")? {
        let path = Path::new(item.as_str().ok_or("Missing path")?);
        let name = path
            .file_name()
            .and_then(|s| s.to_str())
            .ok_or("Invalid file name")?;
        builder.add_path(path, name.as_bytes())?;
    }
    let budget = rars::default_writer_memory_limit().min(768 * 1024 * 1024);
    let resources = WriterResources::default().with_memory_limit(budget);
    if volume.is_some() {
        let parts = builder.write_volumes_to_path(output, false, &resources, None)?;
        println!("{}", serde_json::to_string(&parts)?);
    } else {
        builder.write_to_path_with_resources(output, &resources, None)?;
    }
    Ok(())
}

// Each payload is a sequence of length-prefixed chunks. rars flushes only
// after verifying the member. A broken pipe or failed CRC has no terminator.
struct Payload;
impl Write for Payload {
    fn write(&mut self, bytes: &[u8]) -> io::Result<usize> {
        if bytes.is_empty() {
            return Ok(0);
        }
        let mut out = io::stdout().lock();
        let len = bytes.len().min(1024 * 1024);
        out.write_all(&(len as u32).to_le_bytes())?;
        out.write_all(&bytes[..len])?;
        Ok(len)
    }
    fn flush(&mut self) -> io::Result<()> {
        io::stdout().write_all(&0u32.to_le_bytes())
    }
}

fn read(request: &Value, op: &str, path: &Path, password: Option<&[u8]>) -> Result<()> {
    let options = ArchiveReadOptions::with_optional_password(password)
        .with_threads(rayon::current_num_threads().min(2))
        .with_max_header_count(1_000_000)
        .with_max_header_bytes(256 << 20)
        .with_max_rar50_dictionary_bytes(1024 << 20);
    let first = ArchiveReader::read_path_with_options(path, options)?;
    if op == "repair" {
        let dest = request["destination"]
            .as_str()
            .ok_or("Missing repair destination")?;
        first.repair_recovery_to_path_with_options(Path::new(dest), options)?;
        return Ok(());
    }
    if first.is_first_volume() == Some(false) {
        return Err("Open the first part of the RAR set.".into());
    }
    let mut archives = vec![first];
    while archives.last().unwrap().has_next_volume() == Some(true) {
        let next = archives[0]
            .volume_path(path, archives.len())
            .ok_or("Invalid volume name")?;
        if !next.is_file() || next.is_symlink() {
            return Err(format!("Missing or linked RAR volume: {}", next.display()).into());
        }
        archives.push(ArchiveReader::read_path_with_options(next, options)?);
    }
    let first = &archives[0];
    if op == "test" {
        rars::test_volumes_with_options(&archives, options)?;
        return Ok(());
    }
    if op == "info" {
        let comment = first.comment(password)?.unwrap_or_default();
        println!(
            "{}",
            json!({
                "Comment": String::from_utf8_lossy(&comment),
                "Solid": first.has_solid_flag(), "Locked": first.is_locked(),
                "Protected": first.has_recovery_record(), "Hidden": first.has_encrypted_headers(),
                "Volumes": archives.len(), "Split": first.is_volume()
            })
        );
        return Ok(());
    }
    let encoding = rars::detect_volume_legacy_name_encoding(&archives);
    let members = rars::volume_members(&archives)?;
    if op == "list" {
        for item in &members {
            let m = &item.meta;
            if m.is_redirection {
                return Err("Archive links are not supported.".into());
            }
            let name = item.decoded_name(encoding)?;
            println!(
                "{}",
                json!({
                    "Key": std::str::from_utf8(&name)?, "Folder": m.is_directory,
                    "Size": m.unpacked_size, "Packed": m.packed_size, "Encrypted": m.is_encrypted,
                    "UnixTime": m.modification_time().map(|t| t.unix_seconds()),
                    "Crc": if m.is_encrypted { None } else { item.crc32() }
                })
            );
        }
        return Ok(());
    }
    if op != "stream" {
        return Err("Unknown request".into());
    }
    let mut index = 0;
    rars::extract_volumes_to_with_options(&archives, options, |entry| {
        let member = members
            .get(index)
            .ok_or(rars::Error::InvalidArgument("Unexpected member"))?;
        if member.meta.name != entry.name || member.meta.is_directory != entry.is_directory {
            return Err(rars::Error::InvalidArgument(
                "Archive listing and data differ",
            ));
        }
        let name = member.decoded_name(encoding)?;
        let mut out = io::stdout().lock();
        out.write_all(&(name.len() as u32).to_le_bytes())?;
        out.write_all(&name)?;
        index += 1;
        if entry.is_directory {
            Ok(Box::new(io::sink()))
        } else {
            Ok(Box::new(Payload))
        }
    })?;
    if index != members.len() {
        return Err("Missing archive members".into());
    }
    Ok(())
}

fn run() -> Result<()> {
    // .NET Framework may prepend its console encoding's preamble when it
    // initializes a redirected stdin writer. The request body is always UTF-8.
    let mut input = Vec::new();
    io::stdin()
        .lock()
        .take(16 * 1024 * 1024 + 8)
        .read_to_end(&mut input)?;
    let body = input
        .strip_prefix(b"\xef\xbb\xbf")
        .or_else(|| input.strip_prefix(b"\xff\xfe"))
        .or_else(|| input.strip_prefix(b"\xfe\xff"))
        .unwrap_or(&input);
    let request: Value = serde_json::from_slice(body)?;
    let op = request["operation"].as_str().ok_or("Missing operation")?;
    let path = Path::new(request["path"].as_str().ok_or("Missing path")?);
    let password = request["password"]
        .as_str()
        .filter(|s| !s.is_empty())
        .map(str::as_bytes);
    if op == "stream7z" {
        seven::stream(path)
    } else if op == "deflate" {
        deflate::create(&request, path, rayon::current_num_threads().min(8))
    } else if op == "create7z" {
        seven::create(&request, path, rayon::current_num_threads().min(8))
    } else if op == "create" {
        create(&request, path, password)
    } else {
        read(&request, op, path, password)
    }
}

fn main() {
    if let Err(error) = run() {
        eprintln!("{error}");
        std::process::exit(1);
    }
}
