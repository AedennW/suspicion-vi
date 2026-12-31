# Publishing this repository on GitHub — safely

This repository is already configured for a public GitHub push: source only, no game files, no compiled
binaries, no NVIDIA runtime DLLs, no personal paths, no local stores. Follow the steps in order and do not
skip the checks. Nothing below needs an extra tool installed; the GitHub website and `git` are enough.

---

## 0. What will and will not be published

**Published** (about 1,700 text/source files):

- `src\`, `tests\`, `scripts\` — CompatLab VI source and tests
- `port\suspicion\launcher-src\` — Suspicion launcher C# source, font and generated C-mark assets
- `port\suspicion\engine-src\` — complete fork source of the GPL-3.0-or-later Suspect engine (with its `LICENSE`,
  `NOTICE.md`, `Cargo.lock`, third-party sources and licences)
- `port\suspicion\brand\` — original C-mark icons and `README.md` only
- `port\suspicion\tools\`, `presets\`, `fidelity30.toml`, `LICENSE`, `NOTICE*.md`, `README.md`
- `port\` older scripts, presets, docs, licences; `docs\`; root `README.md`, `LICENSE`, `LICENSE-MIT`, `SECURITY.md`,
  `.gitignore`, `.gitattributes`, `.github\workflows\ci.yml`

**Never published** (blocked by `.gitignore`, and checked by `scripts\check-public.ps1`):

- `C:\Games\GTA6` or any game file/extracted game data
- `references\` (upstream clone plus its build trees)
- `port\suspicion\dlss\`, `dlssnr\`, `streamline\` (NVIDIA redistributables)
- `port\bin\`, `port\suspicion\build\`, `port\suspicion\engine-src\target\`, all `bin\` / `obj\` output
- `port\suspicion\SuspicionLauncher.exe`, `port\suspicion\SuspicionVI.exe`, `*.exe`, `*.dll`, `*.pdb`, archives
- `port\suspicion\logs\`, `logs\`, `backups\`, `cache\`, `temp\`, `reports\`, `artifacts\`
- `port\suspicion\brand\source-*` (local third-party reference art)
- `%LOCALAPPDATA%\SuspicionVI` / `%LOCALAPPDATA%\Suspect` stores, `.env`, keys, certificates, saves

---

## 1. Commit identity check

This repository already has a local git identity that overrides your global one:

```text
user.name  = CompatLab Builder
user.email = builder@compatlab.local
```

That local override is why commits made here will not expose the personal name/email in your global git
config. Check it yourself:

```powershell
git config --local --list
git config --global --get user.email   # your global identity — do not let this get committed by accident
```

Choose what you want shown publicly:

- **Keep the placeholder** (default here, maximum privacy; commits are not linked to your GitHub account):
  leave the local `user.name` / `user.email` as they are.
- **Link commits to GitHub without exposing an email**: set the local name to your GitHub display name and the
  local email to the GitHub noreply address from **GitHub → Settings → Emails → Keep my email addresses private**
  (format `12345678+your-username@users.noreply.github.com`):

  ```powershell
  git config --local user.name "Your Public Name"
  git config --local user.email "12345678+your-username@users.noreply.github.com"
  ```

Do not use your real email address or real full name if you do not want them in the permanent git history.
Git history is effectively permanent once pushed.

---

## 2. Stage, scan, commit

From the repository root:

```powershell
git branch -M main
git add -A
git status --short
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-public.ps1
```

Expected scan result:

```text
PUBLIC CHECK OK (1722 files scanned).
```

(The file count is a snapshot and grows as source files are added. The script exits 0 and prints `PUBLIC CHECK OK`.)

If the script fails, fix every listed item before committing. Review what is staged:

```powershell
# Should show ~1,700 files and no binaries, no `references/`, no `build/`, no `dlss/`, no logs.
git diff --cached --name-only | Measure-Object -Line
git diff --cached --name-only | Select-String -Pattern '\.(exe|dll|pdb|zip|7z|rar|log)$'
git diff --cached --stat | Select-Object -Last 5
```

Commit:

```powershell
git commit -m "Initial public release: CompatLab VI + Suspicion VI"
git log -1 --format="%an <%ae>"
```

Confirm the last line shows the identity you chose in step 1. If it shows personal details, do not push:
reset the commit (`git reset --soft HEAD~1`), fix `git config --local`, and commit again.

---

## 3. Create the GitHub repository

Recommended: create it **private first**, push, verify everything on GitHub, then make it public. That gives
you a safe inspection window.

1. Sign in to <https://github.com> (enable two-factor authentication under Settings → Password and authentication).
2. Open <https://github.com/new>.
3. Repository name: e.g. `suspicion-vi`. Description optional.
4. Visibility: **Private** for the first push.
5. Do **not** tick "Add a README file", "Add .gitignore" or "Choose a license" — this repository already has them,
   and an initialized remote makes the first push messy.
6. Click **Create repository**.

Add the remote and push. `git` will open your browser for GitHub sign-in via Git Credential Manager; never paste
a personal access token into the remote URL or command line, and never commit a token:

```powershell
git remote add origin https://github.com/<your-username>/<repo-name>.git
git remote -v
git push -u origin main
```

`git remote -v` must show a plain `https://github.com/...` URL with no `username:token@` part. If you are asked
for credentials, use the browser sign-in. If a token is required, create a **fine-grained** token limited to this
repository with minimal permissions, use it only at the credential prompt, and never save it into a file in
this repository.

Optional, if you prefer the GitHub CLI and install it yourself later:

```powershell
gh auth login
gh repo create <repo-name> --private --source . --remote origin --push
```

(`gh` is not installed on this machine at the time of writing.)

---

## 4. Verify on GitHub, then go public

On the repository page:

- **Code** tab: file list should show `src/`, `tests/`, `scripts/`, `port/`, `docs/`, `.github/` and no `build/`,
  `dlss/`, `references/`, `SuspicionLauncher.exe` or `SuspicionVI.exe`.
- **Actions** tab: the `ci` workflow should run `check-public`, build/test CompatLab, and build the launcher.
- **Insights → Pulse / Network**: check file count/size roughly matches ~1,700 files.
- **Settings → Security**: enable **Private vulnerability reporting** and **Dependabot alerts**. After the repo is
  public, keep GitHub secret scanning / push protection enabled.

When satisfied: **Settings → General → Danger Zone → Change visibility → Change to public**. Type the repository
name to confirm.

---

## 5. Keeping it clean after publication

- Before every push:

  ```powershell
  git add -A
  pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-public.ps1
  git commit -m "..."
  git push
  ```

- Never `git add -f` a blocked file unless you have read it and are certain. `.gitignore` is the safety net;
  `git add -f` cuts it.
- Do not upload `references/`, `%LOCALAPPDATA%\SuspicionVI`, `%LOCALAPPDATA%\Suspect`, NVIDIA DLLs, game files, or
  your built `SuspicionVI.exe` as repository files. If you later attach binaries to a GitHub Release:
  keep the corresponding source available (this repo does), never bundle NVIDIA DLLs you cannot redistribute,
  and never bundle game files.

### If something private slips in

1. Immediately set the repository back to **Private** (Settings → General → Danger Zone).
2. Rotate/revoke any exposed credential or token first.
3. Remove the file from the whole git history, not just the latest commit — for example with
   `git filter-repo --path <path> --invert-paths --force` (install `git-filter-repo` separately), then
   `git push --force` and ask GitHub Support to purge cached views.
4. Deleting the file in a new commit is not enough: the blob remains in history and forks/caches.

### Licence reminder

The engine fork under `port\suspicion\engine-src` is **GPL-3.0-or-later**. Publishing source and binaries is
allowed under GPL, provided the `LICENSE`, `NOTICE.md`, `NOTICE-SUSPICION.md`, third-party notices and complete
corresponding source stay with it. Original CompatLab and launcher code is MIT (`LICENSE-MIT`). Game assets and
NVIDIA runtime DLLs remain under their own owners' terms and are not licensed by this repository.
