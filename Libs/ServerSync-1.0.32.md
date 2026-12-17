# Pinned ServerSync input

FineDining vendors the shared `valheim-1.0.32-r2` ServerSync build in
`Libs/ServerSync.dll` and merges it into FineDining.dll with ILRepack. It is not
installed as a separate plugin. Builds do not fetch a moving global reference.

- SHA-256: `B4228FF5275B02FB5EF3E939FB798B10E4178F84C565CEE6DC0373731A653F72`
- Assembly version: `1.0.0.0`, file version: `1.0.0.2`.
- Upstream commit: `c57c2aa54e07cdcc7630d6068699ea781622323e`.
- License: MIT-0; see `THIRD-PARTY-NOTICES.txt`.
- Replaces r1 SHA-256 `B4DD786997F4E90D770F09EF3E9D64154754FE7E8EDFB4841795751895B35846`.
- Reproducible source, baseline, build inputs, manifest, API comparison and tests:
  `%USERPROFILE%/.codex/references/valheim/integrations/serversync/versions/valheim-1.0.32-r2/`.

This local build targets the original Valheim 1.0.32 DLLs. Its PeerInfo
patch shares a temporary buffer across r2 copies and restores the original
socket after the last configuration send. Only PlayFab peers use the
PlayFab adapter, which disposes its own temporary compression queue.
The message order, VersionMatch boundary and admin policy are unchanged.

Public/protected API, assembly identity, RPC names and wire format remain the
baseline contracts. FineDining's ConfigSync identity, version policy, config
keys and CustomSyncedValue formats are unchanged. This DLL does not support the
old game runtime through a compatibility fallback.

The reference verification summary covers the shared library in isolation
and in local Pair runs. Steam and PlayFab authentication, live admin changes
and mixed-version installations require separate integration tests.
