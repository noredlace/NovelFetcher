# Running NovelFetcher on Unraid

The app runs as one container: the web UI on port 5080, everything that's yours in `/data`. Images are published to
Docker Hub by the `Docker images` workflow after each merge to master (see "Publishing" below), as
`<your Docker Hub user>/novelfetcher:latest` (plus `sha-<commit>` tags for rollbacks).

## Add the container

Either way, you choose two things that stay out of the repo: the Docker Hub user the images are under, and the folder
for `/data`.

**With the template** ([`docker/unraid/novelfetcher.xml`](../docker/unraid/novelfetcher.xml)):

1. Copy it to the flash drive as `/boot/config/plugins/dockerMan/templates-user/my-novelfetcher.xml`.
2. In that copy, replace `YOUR_DOCKERHUB_USER` with your Docker Hub user.
3. Docker tab > Add Container > Template: `NovelFetcher`. Set **Data** to your folder, check **TZ**, Apply.

**By hand** (Docker tab > Add Container, Advanced View on):

| Field | Value |
| --- | --- |
| Repository | `<your Docker Hub user>/novelfetcher:latest` |
| Network type | Bridge |
| Extra parameters | `--shm-size=2g --stop-timeout=90` |
| Port | container `5080` → host `5080` (TCP) |
| Path | container `/data` → your folder (read/write) |
| Variable `TZ` | e.g. `America/Chicago` |
| Variables `PUID` / `PGID` | `99` / `100` (the defaults; only needed to change them) |
| WebUI | `http://[IP]:[PORT:5080]/` |

Notes:

- **The data folder** must be on a cache pool or an unassigned disk, not a `/mnt/user/...` share: the database is
  SQLite, and its file locks aren't reliable on the user share. Back it up like other appdata; the database is also
  copied to `webscrape.db.bak` at every start.
- `--shm-size=2g`: Chrome needs more shared memory than Docker's default 64 MB.
- `--stop-timeout=90`: on a stop or an update, running jobs finish the chapter in progress first (up to a minute).
- Home network only: the UI has no login. For remote access use your VPN, never a port forward.

## First start

- With an empty data folder, the app starts with the starter novel list and Calibre **off**.
- Calibre (optional): Settings page > Calibre: switch on "Upload to Calibre", enter the server URL (as Unraid sees it),
  library, username and password, Save. The password is stored encrypted in `/data` and never shown again. The
  template's `CALIBRE_*` variables can hold these instead; if set, they win over the Settings page.
- Check a site with "Test a chapter page" on the Sites page, then run a novel from the Novels page.

## Moving from the PC

1. Stop the app on the PC (Ctrl+C).
2. Copy the **contents** of the PC's `novels/` folder (`webscrape.db` and each novel's folder) into the data folder,
   so `webscrape.db` sits at its top level (not inside a `novels/` subfolder). **Leave out `keys/`.**
3. Start the container, then on the Settings page enter the Calibre password again and Save.
4. Don't run the PC app and the container against the same novels at the same time.

Why the password has to be entered again: on Windows, the key files in `keys/` are themselves locked to your Windows
account, so Linux can't use them, and a password saved on the PC can't be decrypted in the container ("The saved
Calibre password can't be decrypted"). Everything else (novels, sites, settings, progress) moves over as is. If you
already copied `keys/`: stop the container, delete the `keys` folder, start it, and enter the password again.

## Updates

- The Auto Update plugin (Community Applications) updates it on a schedule, or use "Check for updates" on the Docker
  tab. Only the small app layer changes on most updates; the ~2 GB tools layer changes about once a month.
- To roll back, set the Repository to a `...:sha-<commit>` tag from Docker Hub, Apply, and set it back to `:latest`
  later.

## Publishing (repo owner)

The `Docker images` workflow (`.github/workflows/docker.yml`) needs two repository secrets, under GitHub > the repo >
Settings > Secrets and variables > Actions > New repository secret:

- `DOCKER_USERNAME`: the Docker Hub user.
- `DOCKER_PASSWORD`: best a Docker Hub personal access token (Docker Hub > Account settings > Personal access tokens >
  Generate, access "Read & Write") rather than the account password; with two-factor sign-in a token is required.

It runs after the Tests workflow passes on master; "Run workflow" on the Actions tab runs it by hand (tick "Rebuild
the tools image" to refresh Chrome and calibredb right away).
