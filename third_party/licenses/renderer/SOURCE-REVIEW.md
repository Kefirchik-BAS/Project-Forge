# Optional renderer notices
This source-level notice bundle accompanies only the optional bgfx-enabled
GPU diagnostic distribution. It is not a decision on the license of Project
Forge itself, or a claim that every optional library is part of the final
Windows binary.

Pinned source archives verified by SHA-256 (the same as ForgeBgfx.cmake):
- bgfx: 991098b5e9bd56d09c09c8d97ed144b098557d86
- bx: 48c6256c69b6e365357ff5d7c05dbafe91ad7b9a
- bimg: 8ac8ecf85671fb4923bf8e4ca53c1af38563298a
- bgfx.cmake: bde764cb5c705241fb9cb1bab22cc9e7327e61cb

The three runtime projects have byte-identical BSD-2-Clause license texts.
Notice text is preserved; line endings and trailing blank EOF lines are normalized.
The CC0 text covers the build-only CMake wrapper. Additional notices come
from the following exact source paths:
- bx/src/dtoa.cpp: original Milo Yip MIT notice; bx/include/compat/msvc/dirent.h:
  original header notice plus MIT text from the [Dirent source tag](https://github.com/tronkko/dirent/blob/1.23.2/LICENSE)
  (header copyright year kept separately; no claim that the vendored header matches that tag).
- bgfx/3rdparty/directx-headers/LICENSE; bgfx/3rdparty/renderdoc/renderdoc_app.h
  (original MIT header notice; RenderDoc's DLL is not in this package).
- bgfx/3rdparty/khronos: verbatim copyright and license comment blocks from
  all 49 vendored API headers, including platform-conditional declarations.
  Vulkan header version 361; corresponding upstream [MIT](https://github.com/KhronosGroup/Vulkan-Headers/blob/v1.4.361/LICENSES/MIT.txt)
  and [Apache-2.0](https://github.com/KhronosGroup/Vulkan-Headers/blob/v1.4.361/LICENSES/Apache-2.0.txt)
  legal texts retained; the original copyright notices also remain listed.
- bimg/3rdparty/astc-encoder and bimg/3rdparty/tinyexr/deps/miniz: library
  notices retained conservatively because the CMake wrapper references them
  even with bimg decoding disabled. This does not claim their code was
  retained by the final linker.

The optional artifact does not contain shaderc.exe or other separate build
tools. bgfx embeds VGA bitmap font data in src/charset.h, which carries the
upstream bgfx license declaration; independent older asset provenance and
full Windows linker closure still need review before production enablement.
No new upstream dependency or change to GPU settings is introduced here.
