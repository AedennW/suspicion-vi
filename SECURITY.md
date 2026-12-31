# Security policy

## Reporting a vulnerability

Do not open a public issue for a security problem. Use this repository's
**Security -> Report a vulnerability** (GitHub private vulnerability
reporting) instead. Include the affected file or component, steps to
reproduce, and the impact you believe it has.

## Secrets and private data

This repository is meant to contain source, documentation and original
brand assets only. It must never contain:

- game installs, game archives or extracted game data
- `%LOCALAPPDATA%\SuspicionVI`, `%LOCALAPPDATA%\Suspect` or other local stores
- NVIDIA DLSS / Streamline runtime DLLs
- personal paths, usernames, email addresses, tokens, keys or save files
- build output, logs or benchmark captures

Run `pwsh -NoProfile -File scripts/check-public.ps1` before every push. It
scans every file git would publish for personal paths, secret-shaped strings,
prohibited binaries and oversized files.

If a secret or personal file is committed by accident, treat it as exposed:
revoke or rotate the credential first, then remove it from history with
`git filter-repo` (or the GitHub secret-scanning support flow) before making
the repository public.
