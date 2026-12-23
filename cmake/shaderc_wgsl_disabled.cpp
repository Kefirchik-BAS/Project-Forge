#include "shaderc.h"

namespace bgfx
{
    // Reject WGSL explicitly in Forge's DXBC/GLSL-only shader compiler.
    bool compileWgslShader(const Options&, uint32_t, const bx::StringView&, bx::WriterI*, bx::WriterI*)
    {
        return false;
    }
}
