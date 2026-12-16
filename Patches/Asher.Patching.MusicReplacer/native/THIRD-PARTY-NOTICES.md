# Third-party notices - MusicReplacer module

## FAudio

- Project: FAudio — XAudio Reimplementation for FNA
- Upstream: https://github.com/FNA-XNA/FAudio
- Version: 26.12
- Tag commit: `fc207d37223bc93d8e00e0db6f679b289d08e8e3`
- Source archive: `FAudio-26.12.tar.gz` SHA-256 `34686965d6bcf0199c96bff25a17b00513bb032d6340aaf9b81d74f12e4f14dc`
- Build source status: built from the upstream 26.12 tag without local source patches (recipe in `README.md`)
- License: zlib; full text in `LICENSE` in this directory
- Distributed binary: `FAudio.dll` (PE32 x86, 279,040 bytes)
- SHA-256: `739e1f6c584e52f92bba33b79b256555b05aaf0298f46c2c093dfe49f62e0640`
- Build: MSVC x86 `/MT`, Win32/WASAPI, no SDL, no WMA, no SSE3
- Native dependencies: `ole32`, `MFPlat`, `MFReadWrite`, `PROPSYS`, `KERNEL32`

The binary is loaded from the module support directory by absolute path. It is not loaded from
`PATH` and is not shared with the game's XAudio2/XACT path.
