//! Where releases come from, and the `release.json` manifest that describes one. Shared by the launcher app (install, updates)
//! and by [`crate::launch`]'s version gate ([`crate::version`]), so both ask GitHub the same way.
//!
//! Player releases are GitHub releases of the **public** source repository ([`RELEASES_REPO`], `notgonnaleo/nightclash`,
//! named `notgonnaleo/nightreign-pvp` from 2026-11-23 to 2026-11-24, GitHub redirects the old name; before that `aspherya/nightreign-pvp-releases`). Every release carries three assets: `release.json` (this
//! manifest), the player zip, and the launcher exe. `scripts\publish-ci-release.ps1` uploads the release from CI.
//!
//! LAUNCH-CHECK (2026-12-04): everything is fetched from the plain download links
//! (`github.com/<repo>/releases/latest/download/release.json`, `github.com/<repo>/releases/download/<tag>/<asset>`), never from
//! `api.github.com`: the API allows 60 requests an hour per IP address without a token, and a player behind a shared IP ran out
//! and could not play. The download links have no such limit. `releases/latest` is the newest release that is neither a draft
//! nor a prerelease. No token is ever sent; every asset's SHA-256 is checked against the manifest before install.
//!
//! When GitHub cannot be reached, [`latest`] answers the manifest of the last successful check if it is under
//! [`CACHE_MAX_AGE`] old ([`Manifest::cached_hours`] says so), kept in `%LOCALAPPDATA%\NightreignPvP\last-release.json`.
//!
//! For testing without GitHub: `NRPVP_RELEASE_DIR=<folder holding release.json and the zip>` reads a local folder instead;
//! `NRPVP_RELEASES_REPO=<owner/name>` points at another repository.

use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::time::Duration;

use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};

pub const RELEASES_REPO: &str = match option_env!("NRPVP_RELEASES_REPO") {
    Some(repo) => repo,
    None => "notgonnaleo/nightclash",
};
/// Seamless Co-op for Nightreign, by Yui. The GitHub repository holds only data files today (no releases); the mod itself is
/// published on Nexus Mods. The launcher installs from a GitHub release if one ever appears, else guides the Nexus download.
pub const SC_GITHUB_REPO: &str = "yuiamoroll/NightreignSeamlessCoopRelease";
pub const SC_NEXUS_URL: &str = "https://www.nexusmods.com/eldenringnightreign/mods/3?tab=files";

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Asset {
    pub name: String,
    pub sha256: String,
    pub size: u64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct GamePin {
    /// e.g. "1.03.3"
    pub version: String,
    pub exe_sha256: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ScPin {
    /// e.g. "1.1.3"
    pub version: String,
    pub nrsc_sha256: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Manifest {
    pub schema: u32,
    /// e.g. "0.2.0"
    pub version: String,
    /// The GitHub tag, e.g. "v0.2.0".
    pub tag: String,
    /// "YYYY-MM-DD"
    pub published: String,
    /// Patch notes, plain text; blank lines separate paragraphs, lines starting with "- " are list items.
    #[serde(default)]
    pub notes: String,
    pub zip: Asset,
    #[serde(default)]
    pub launcher: Option<Asset>,
    pub game: GamePin,
    pub seamless_coop: ScPin,
    /// Players per match in this build (mm_max_players).
    #[serde(default)]
    pub match_players: Option<u32>,
    /// Not in `release.json`: set by [`latest`] when GitHub could not be reached and this is the last successful check, this many
    /// hours old.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub cached_hours: Option<u64>,
}

pub enum Source {
    GitHub(String),
    Local(PathBuf),
}

pub fn source() -> Source {
    if let Some(dir) = std::env::var_os("NRPVP_RELEASE_DIR") {
        return Source::Local(PathBuf::from(dir));
    }
    Source::GitHub(
        std::env::var("NRPVP_RELEASES_REPO").unwrap_or_else(|_| RELEASES_REPO.to_string()),
    )
}

pub fn releases_page() -> String {
    match source() {
        Source::GitHub(repo) => format!("https://github.com/{repo}/releases"),
        Source::Local(dir) => dir.display().to_string(),
    }
}

/// How long a small request (release info, `release.json`) may take in all. The version gate waits on it before the game starts.
const SMALL_REQUEST_TIMEOUT: Duration = Duration::from_secs(10);

/// `total` = the whole request's time limit; `None` for large downloads (the zip), which may take minutes.
/// Where a player downloads the newest zip by hand (the version gate's message).
pub fn download_page() -> String {
    match source() {
        Source::GitHub(repo) => format!("https://github.com/{repo}/releases/latest"),
        Source::Local(dir) => dir.display().to_string(),
    }
}

fn client(total: Option<Duration>) -> Result<reqwest::blocking::Client, String> {
    reqwest::blocking::Client::builder()
        .user_agent(concat!("Nightclash-Launcher/", env!("CARGO_PKG_VERSION")))
        .connect_timeout(Duration::from_secs(8))
        .timeout(total)
        .build()
        .map_err(|e| format!("Could not start the download client: {e}"))
}

/// The download client: like [`client`], but redirects stay on HTTPS GitHub hosts (github.com sends the file from its CDN,
/// `*.githubusercontent.com`).
fn download_client(total: Option<Duration>) -> Result<reqwest::blocking::Client, String> {
    let policy = reqwest::redirect::Policy::custom(|attempt| {
        if attempt.previous().len() >= 10 {
            attempt.error("too many redirects")
        } else if github_host(attempt.url()) {
            attempt.follow()
        } else {
            attempt.stop()
        }
    });
    reqwest::blocking::Client::builder()
        .user_agent(concat!("Nightclash-Launcher/", env!("CARGO_PKG_VERSION")))
        .connect_timeout(Duration::from_secs(8))
        .timeout(total)
        .redirect(policy)
        .build()
        .map_err(|e| format!("Could not start the download client: {e}"))
}

fn github_host(url: &reqwest::Url) -> bool {
    url.scheme() == "https"
        && url.host_str().is_some_and(|h| {
            h == "github.com" || h.ends_with(".github.com") || h.ends_with(".githubusercontent.com")
        })
}

/// The download link of asset `name` of release `tag` (`None` = the latest stable release) in `repo` (`owner/name`).
fn download_url(repo: &str, tag: Option<&str>, name: &str) -> Result<reqwest::Url, String> {
    let parts: Vec<_> = repo.split('/').collect();
    if parts.len() != 2
        || parts.iter().any(|p| {
            p.is_empty()
                || *p == "."
                || *p == ".."
                || !p
                    .bytes()
                    .all(|c| c.is_ascii_alphanumeric() || b"._-".contains(&c))
        })
    {
        return Err("The GitHub repository must be owner/name.".into());
    }
    // Built from fixed parts and escaped path segments: a tag or asset name from a manifest cannot leave this repository.
    let mut url = reqwest::Url::parse("https://github.com").map_err(|e| e.to_string())?;
    {
        let mut path = url.path_segments_mut().map_err(|_| "Invalid GitHub URL.")?;
        path.extend([parts[0], parts[1], "releases"]);
        match tag {
            None => path.extend(["latest", "download"]),
            Some(tag) => path.extend(["download", tag]),
        };
        path.push(name);
    }
    Ok(url)
}

/// GET a release file from GitHub's download links (see the module notes); an error in player words unless 2xx.
fn download(
    repo: &str,
    tag: Option<&str>,
    name: &str,
    total: Option<Duration>,
) -> Result<reqwest::blocking::Response, String> {
    let response = download_client(total)?
        .get(download_url(repo, tag, name)?)
        .send()
        .map_err(|_| "Could not reach GitHub. Check your connection and try again.")?;
    match response.status().as_u16() {
        200..=299 => Ok(response),
        404 if tag.is_none() => Err("No published release was found yet. Try again later.".into()),
        404 => Err(format!("The release is missing {name}.")),
        status @ (403 | 429) => Err(format!(
            "GitHub refused the download for now (it answered {status}). Try again in a few minutes."
        )),
        status => Err(format!("GitHub answered {status}; try again later.")),
    }
}

/// How old the last successful check may be and still let the game start when GitHub cannot be reached.
pub const CACHE_MAX_AGE: Duration = Duration::from_secs(24 * 60 * 60);

fn cache_path() -> Option<PathBuf> {
    let base = std::env::var_os("LOCALAPPDATA")?;
    Some(
        PathBuf::from(base)
            .join("NightreignPvP")
            .join("last-release.json"),
    )
}

fn now_secs() -> u64 {
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map_or(0, |d| d.as_secs())
}

/// The cache file's text: when the check succeeded and the manifest it got.
fn cache_text(checked: u64, manifest: &str) -> String {
    serde_json::json!({ "checked": checked, "manifest": manifest }).to_string()
}

/// The cached manifest if the check it came from is at most [`CACHE_MAX_AGE`] old at `now`. A check "from the future" (the clock
/// was moved back) does not count. Kept pure for the unit test.
fn from_cache(text: &str, now: u64) -> Option<Manifest> {
    let v: serde_json::Value = serde_json::from_str(text).ok()?;
    let checked = v.get("checked")?.as_u64()?;
    let age = now.checked_sub(checked)?;
    if age > CACHE_MAX_AGE.as_secs() {
        return None;
    }
    let mut m = parse(v.get("manifest")?.as_str()?).ok()?;
    m.cached_hours = Some(age / 3600);
    Some(m)
}

/// The latest release's manifest. When GitHub cannot be reached, the last successful check's manifest if it is recent enough
/// ([`CACHE_MAX_AGE`]), marked with [`Manifest::cached_hours`]; else the error.
pub fn latest() -> Result<Manifest, String> {
    let repo = match source() {
        Source::Local(dir) => {
            return parse(
                &std::fs::read_to_string(dir.join("release.json"))
                    .map_err(|e| format!("No release.json in {}: {e}", dir.display()))?,
            )
        }
        Source::GitHub(repo) => repo,
    };
    let fetched =
        download(&repo, None, "release.json", Some(SMALL_REQUEST_TIMEOUT)).and_then(|r| {
            r.text()
                .map_err(|_| "Could not read the release manifest.".to_string())
        });
    match fetched {
        Ok(text) => {
            // A damaged or too-new manifest is a real answer: no fallback to the cache.
            let m = parse(&text)?;
            if let Some(path) = cache_path() {
                let _ = std::fs::create_dir_all(path.parent().unwrap_or(&path));
                let _ = std::fs::write(&path, cache_text(now_secs(), &text));
            }
            Ok(m)
        }
        Err(why) => cache_path()
            .and_then(|p| std::fs::read_to_string(p).ok())
            .and_then(|t| from_cache(&t, now_secs()))
            .ok_or(why),
    }
}

pub fn parse(text: &str) -> Result<Manifest, String> {
    let m: Manifest =
        serde_json::from_str(text).map_err(|e| format!("The release info is damaged: {e}"))?;
    if m.schema != 1 {
        return Err(format!(
            "This release needs a newer launcher (release format {}). Download the new launcher from the releases page.",
            m.schema
        ));
    }
    Ok(m)
}

/// Downloads (or, for a local source, copies) `asset` of release `m` into `dest`, calling `progress(done, total)`, and checks its
/// SHA-256 against the manifest.
pub fn fetch_asset(
    m: &Manifest,
    asset: &Asset,
    dest: &Path,
    progress: impl FnMut(u64, u64),
) -> Result<(), String> {
    let reader: Box<dyn Read> = match source() {
        Source::Local(dir) => Box::new(
            std::fs::File::open(dir.join(&asset.name))
                .map_err(|e| format!("Could not open {}: {e}", asset.name))?,
        ),
        // From the manifest's own tag: a wrong tag finds no file (404) or another file (the checksum below refuses it).
        Source::GitHub(repo) => Box::new(download(&repo, Some(&m.tag), &asset.name, None)?),
    };
    let hash = copy_hashed(reader, dest, asset.size, progress)?;
    if !hash.eq_ignore_ascii_case(&asset.sha256) {
        let _ = std::fs::remove_file(dest);
        return Err(format!(
            "The download of {} is damaged (checksum differs). Try again.",
            asset.name
        ));
    }
    Ok(())
}

/// GET `url` (redirects followed); an error unless 2xx.
pub fn open_url(url: &str) -> Result<reqwest::blocking::Response, String> {
    let resp = client(None)?
        .get(url)
        .send()
        .map_err(|e| format!("Download failed: {e}"))?;
    if !resp.status().is_success() {
        return Err(format!(
            "Download failed: the server answered {} for {url}",
            resp.status()
        ));
    }
    Ok(resp)
}

/// Streams `reader` into `dest`, returns the SHA-256 (upper-case hex).
pub fn copy_hashed(
    mut reader: impl Read,
    dest: &Path,
    total: u64,
    mut progress: impl FnMut(u64, u64),
) -> Result<String, String> {
    let mut out = std::fs::File::create(dest)
        .map_err(|e| format!("Could not write {}: {e}", dest.display()))?;
    let mut hasher = Sha256::new();
    let mut buf = vec![0u8; 256 * 1024];
    let mut done = 0u64;
    loop {
        let n = reader
            .read(&mut buf)
            .map_err(|e| format!("Download interrupted: {e}"))?;
        if n == 0 {
            break;
        }
        hasher.update(&buf[..n]);
        out.write_all(&buf[..n])
            .map_err(|e| format!("Could not write {}: {e}", dest.display()))?;
        done += n as u64;
        progress(done, total.max(done));
    }
    out.flush().map_err(|e| e.to_string())?;
    Ok(hex(&hasher.finalize()))
}

pub fn sha256_file(path: &Path) -> Result<String, String> {
    let f =
        std::fs::File::open(path).map_err(|e| format!("Could not read {}: {e}", path.display()))?;
    let mut reader = std::io::BufReader::with_capacity(1 << 20, f);
    let mut hasher = Sha256::new();
    std::io::copy(&mut reader, &mut hasher).map_err(|e| e.to_string())?;
    Ok(hex(&hasher.finalize()))
}

fn hex(bytes: &[u8]) -> String {
    bytes.iter().map(|b| format!("{b:02X}")).collect()
}

/// A zip asset of the latest GitHub release of Seamless Co-op for Nightreign, if there is one.
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ScRelease {
    pub tag: String,
    pub name: String,
    pub url: String,
    pub size: u64,
}

pub fn sc_github_release() -> Result<Option<ScRelease>, String> {
    #[derive(Deserialize)]
    struct Rel {
        tag_name: String,
        assets: Vec<RelAsset>,
    }
    #[derive(Deserialize)]
    struct RelAsset {
        name: String,
        browser_download_url: String,
        size: u64,
    }
    let url = format!("https://api.github.com/repos/{SC_GITHUB_REPO}/releases/latest");
    let resp = client(Some(SMALL_REQUEST_TIMEOUT))?
        .get(&url)
        .header("Accept", "application/vnd.github+json")
        .send()
        .map_err(|e| format!("Could not reach GitHub: {e}"))?;
    if resp.status() == reqwest::StatusCode::NOT_FOUND {
        return Ok(None);
    }
    if !resp.status().is_success() {
        return Err(format!("GitHub answered {}", resp.status()));
    }
    let rel: Rel = resp.json().map_err(|e| e.to_string())?;
    Ok(rel
        .assets
        .into_iter()
        .find(|a| a.name.to_ascii_lowercase().ends_with(".zip"))
        .map(|a| ScRelease {
            tag: rel.tag_name,
            name: a.name,
            url: a.browser_download_url,
            size: a.size,
        }))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn download_urls_stay_on_github_and_escape_tag_paths() {
        let latest = download_url("notgonnaleo/nightclash", None, "release.json").unwrap();
        assert_eq!(
            latest.as_str(),
            "https://github.com/notgonnaleo/nightclash/releases/latest/download/release.json"
        );
        let url = download_url("notgonnaleo/nightclash", Some("v1/../x"), "a/b.zip").unwrap();
        assert_eq!(url.host_str(), Some("github.com"));
        assert_eq!(
            url.path(),
            "/notgonnaleo/nightclash/releases/download/v1%2F..%2Fx/a%2Fb.zip"
        );
        for repo in [
            "https://evil.example/repo",
            "owner/repo/extra",
            "../repo",
            "owner/repo?token=secret",
        ] {
            assert!(download_url(repo, None, "release.json").is_err());
        }
    }

    #[test]
    fn redirects_only_to_https_github_hosts() {
        let ok = |u: &str| github_host(&reqwest::Url::parse(u).unwrap());
        assert!(ok("https://github.com/x"));
        assert!(ok("https://objects.githubusercontent.com/x"));
        assert!(ok("https://release-assets.githubusercontent.com/x"));
        assert!(!ok("http://github.com/x"));
        assert!(!ok("https://github.com.evil.example/x"));
        assert!(!ok("https://evilgithub.com/x"));
    }

    #[test]
    fn the_cache_counts_for_a_day_only() {
        let day = CACHE_MAX_AGE.as_secs();
        let text = cache_text(1_000_000, SAMPLE);
        let m = from_cache(&text, 1_000_000 + 5 * 3600).unwrap();
        assert_eq!((m.version.as_str(), m.cached_hours), ("0.2.0", Some(5)));
        assert!(from_cache(&text, 1_000_000 + day).is_some());
        assert!(from_cache(&text, 1_000_000 + day + 1).is_none());
        // The clock was moved back: not trusted.
        assert!(from_cache(&text, 999_999).is_none());
        assert!(from_cache("not json", 1_000_000).is_none());
        assert!(from_cache(&cache_text(1_000_000, "{}"), 1_000_000).is_none());
        // `cached_hours` never comes from a published release.json, and is not written when unset.
        assert!(parse(SAMPLE).unwrap().cached_hours.is_none());
        assert!(!serde_json::to_string(&parse(SAMPLE).unwrap())
            .unwrap()
            .contains("cached_hours"));
    }

    const SAMPLE: &str = r#"{
      "schema": 1, "version": "0.2.0", "tag": "v0.2.0", "published": "2026-11-06",
      "notes": "First public build.\n\n- Solo Battle Royale",
      "zip": { "name": "Nightclash.zip", "sha256": "AB", "size": 10 },
      "game": { "version": "1.03.3", "exe_sha256": "95" },
      "seamless_coop": { "version": "1.1.3", "nrsc_sha256": "24" },
      "match_players": 2
    }"#;

    #[test]
    fn parses_a_manifest_without_optional_fields() {
        let m = parse(SAMPLE).unwrap();
        assert_eq!(m.tag, "v0.2.0");
        assert!(m.launcher.is_none());
        assert_eq!(m.match_players, Some(2));
    }

    #[test]
    fn a_newer_schema_asks_for_a_new_launcher() {
        let err = parse(&SAMPLE.replace("\"schema\": 1", "\"schema\": 2")).unwrap_err();
        assert!(err.contains("newer launcher"));
    }

    /// Network: `cargo test -p nrpvp-launcher -- --ignored live_github`. Reads the real latest manifest through the download link
    /// and downloads its launcher exe, checksum checked.
    #[test]
    #[ignore]
    fn live_github_latest_and_asset() {
        let m = latest().unwrap();
        assert!(
            m.cached_hours.is_none(),
            "GitHub answered, so not the cache"
        );
        let asset = m.launcher.as_ref().expect("the release has a launcher");
        let dest = std::env::temp_dir().join(format!("nrpvp-live-{}", std::process::id()));
        fetch_asset(&m, asset, &dest, |_, _| {}).unwrap();
        let _ = std::fs::remove_file(dest);
    }

    #[test]
    fn copy_hashed_matches_sha256() {
        let dest = std::env::temp_dir().join(format!("nrpvp-app-hash-{}", std::process::id()));
        let mut seen = 0;
        let h = copy_hashed(&b"abc"[..], &dest, 3, |d, _| seen = d).unwrap();
        assert_eq!(
            h,
            "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD"
        );
        assert_eq!(seen, 3);
        assert_eq!(sha256_file(&dest).unwrap(), h);
        let _ = std::fs::remove_file(dest);
    }
}
