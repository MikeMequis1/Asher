# FAudio native dependency

| Item | Value |
|---|---|
| Version | 26.12 |
| Tag commit | `fc207d37223bc93d8e00e0db6f679b289d08e8e3` |
| Source archive | `FAudio-26.12.tar.gz` SHA-256 `34686965d6bcf0199c96bff25a17b00513bb032d6340aaf9b81d74f12e4f14dc`; built without local source patches |
| License | zlib (`LICENSE` in the FAudio source archive) |
| Architecture | PE32 x86 |
| Build | MSVC `/MT`, Win32/WASAPI, no SDL, no WMA, no SSE3 |
| DLL | `FAudio.dll`, 279,040 bytes |
| SHA-256 | `739e1f6c584e52f92bba33b79b256555b05aaf0298f46c2c093dfe49f62e0640` |
| Dependencies | `ole32`, `MFPlat`, `MFReadWrite`, `PROPSYS`, `KERNEL32` |

Build recipe (FAudio source `26.12`):

```bat
call "...\vcvarsall.bat" x86
cmake -S FAudio-26.12 -B build-win32-mt -G Ninja ^
  -DCMAKE_BUILD_TYPE=Release ^
  -DCMAKE_C_FLAGS_RELEASE="/MT /O2 /Ob2 /DNDEBUG" ^
  -DPLATFORM_WIN32=ON -DBUILD_SDL3=OFF -DWMA_DECODING=OFF ^
  -DBUILD_TESTS=OFF -DBUILD_UTILS=OFF -DBUILD_SSE3=OFF ^
  -DBUILD_SHARED_LIBS=ON -DFAUDIO_INSTALL=OFF
cmake --build build-win32-mt
```

Do not replace this binary with an arbitrary system FAudio. The module loads it from its support
folder by absolute path.

## License and notices

The full zlib license text is in [`LICENSE`](LICENSE); the version, origin, build and binary hash
are in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). Both files are part of the distributed
module directory.
