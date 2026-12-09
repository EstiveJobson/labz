# ngspice (x64, shared library)

LABZ runs ngspice in process through P/Invoke from `core/Labz.Spice`. This folder holds the unmodified Windows x64 binaries and their licence texts. The build copies both into the app output (`native/ngspice/x64/` and `licenses/ngspice/`).

## Source

- ngspice 47, official release folder: https://sourceforge.net/projects/ngspice/files/ng-spice-rework/47/
- `ngspice-47_dll_64.7z` (4,385,088 bytes, SHA-256 `5bf5eec7db989f74849cdb32f7df62693f4f149cceeebcbd222eb35c2bb821eb`): `Spice64_dll/dll-vs/ngspice.dll` and `Spice64_dll/dll-vs/libomp140.x86_64.dll`.
- `ngspice-47_64.7z` (13,814,879 bytes, SHA-256 `59225971bd68cdd1199443649aa4615a9e6d684933f205ab49006a3942518f5a`): `Spice64/bin/sndfile.dll`, `Spice64/bin/samplerate.dll` and `Spice64/docs/COPYING`.

`ngspice.dll` from the DLL archive imports `sndfile.dll` and `samplerate.dll`, which that archive does not contain, so Windows refuses to load it alone (error 126). The two libraries come from the full build of the same release. Nothing else from either archive is used: no code models (`*.cm`), OSDI models, headers or `spinit`.

## Files

| File | SHA-256 | Licence |
|---|---|---|
| `x64/ngspice.dll` | `0ad7c4ce9794efaefed12552a077de63fc021fe2c98c164831e8bb92d3d72d9e` | Modified BSD, with the exceptions listed in `licenses/ngspice-COPYING.txt` (KLU and numparam are LGPLv2) |
| `x64/libomp140.x86_64.dll` | `644c49149f8a5d9275a83e9331a0adbd14620f930190e985d30b842107123597` | LLVM OpenMP runtime, Apache-2.0 with LLVM Exceptions (`licenses/llvm-openmp-LICENSE.txt`), as redistributed with Microsoft Visual Studio; shipped by ngspice in its DLL package |
| `x64/sndfile.dll` | `4e3bd2de8e1485110eaebef8e1239471f73d608773831c323bf528e05645655e` | libsndfile 1.2.2, LGPL-2.1 (`licenses/libsndfile-COPYING.txt`) |
| `x64/samplerate.dll` | `2e24802f94b584173de7358a5f26d3147226f417dcebeb69bee98994022483ce` | libsamplerate, BSD-2-Clause (`licenses/libsamplerate-COPYING.txt`) |

`licenses/ngspice-COPYING.txt` is `docs/COPYING` from the ngspice 47 package. `licenses/libsndfile-COPYING.txt` and `licenses/libsamplerate-COPYING.txt` are the `COPYING` files of the upstream libsndfile and libsamplerate repositories. `licenses/llvm-openmp-LICENSE.txt` is the Apache License 2.0 with the LLVM Exceptions, the licence of the LLVM project (https://llvm.org/LICENSE.txt). All of these libraries are loaded dynamically and are not modified.

## Source code

The LGPL parts are libsndfile, a separate DLL, and the KLU and numparam parts of `ngspice.dll`. Both DLLs are loaded at run time and can be replaced. The complete, unmodified source code of the releases LABZ ships is here:

- ngspice 47: https://sourceforge.net/projects/ngspice/files/ng-spice-rework/47/ngspice-47.tar.gz/download
- libsndfile 1.2.2: https://github.com/libsndfile/libsndfile/releases/download/1.2.2/libsndfile-1.2.2.tar.xz

Written offer: for at least three years after each LABZ release, anyone who asks through an issue on the LABZ GitHub repository gets a copy of this source code from the LABZ maintainers, for no more than the cost of sending it.

## Updating

Replace the four DLLs together from one ngspice release, update the table and the hashes, and run `dotnet test` (the `Spice` tests load the DLL and run every analysis).
