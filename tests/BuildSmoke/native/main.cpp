#include <iostream>
#include <string_view>

/// @brief Runs the native toolchain smoke test without initializing engine systems.
/// @param argc Number of command-line arguments supplied by the process.
/// @param argv Command-line argument values; only the optional self-test switch is read.
/// @return Zero when the build probe succeeds, otherwise a non-zero diagnostic code.
int main(const int argc, char** argv)
{
    constexpr std::string_view self_test_argument{"--self-test"};

    if (argc == 2 && std::string_view{argv[1]} == self_test_argument)
    {
        std::cout << "Project Forge native build smoke test: PASS\n";
        return 0;
    }

    std::cout << "Project Forge native build probe (C++20)\n";
    return 0;
}
