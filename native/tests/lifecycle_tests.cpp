#include <forge/core/lifecycle.hpp>

#include <cassert>
#include <stdexcept>
#include <vector>

namespace
{
    /// @brief Verifies successful initialization and reverse-order idempotent shutdown.
    void test_successful_lifecycle()
    {
        using forge::core::LifecycleController;
        using forge::core::LifecycleStep;
        using forge::core::LifecycleState;
        using forge::core::Result;

        LifecycleController controller;
        std::vector<int> order;

        const std::vector<LifecycleStep> steps{
            {[&order] { order.push_back(1); return Result::success; }, [&order] { order.push_back(-1); }},
            {[&order] { order.push_back(2); return Result::success; }, [&order] { order.push_back(-2); }}
        };

        assert(controller.initialize(steps) == Result::success);
        assert(controller.state() == LifecycleState::initialized);
        assert(controller.shutdown() == Result::success);
        assert(controller.shutdown() == Result::success);
        assert(controller.state() == LifecycleState::shutdown);
        assert((order == std::vector<int>{1, 2, -2, -1}));
    }

    /// @brief Verifies that a failed initializer rolls back only previously completed steps.
    void test_initialization_rollback()
    {
        using forge::core::LifecycleController;
        using forge::core::LifecycleStep;
        using forge::core::LifecycleState;
        using forge::core::Result;

        LifecycleController controller;
        std::vector<int> order;

        const std::vector<LifecycleStep> steps{
            {[&order] { order.push_back(1); return Result::success; }, [&order] { order.push_back(-1); }},
            {[&order] { order.push_back(2); return Result::initialization_failed; }, [&order] { order.push_back(-2); }}
        };

        assert(controller.initialize(steps) == Result::initialization_failed);
        assert(controller.state() == LifecycleState::failed);
        assert(controller.shutdown() == Result::success);
        assert((order == std::vector<int>{1, 2, -1}));
    }

    /// @brief Verifies that shutdown continues after a cleanup callback throws.
    void test_shutdown_continues_after_cleanup_failure()
    {
        using forge::core::LifecycleController;
        using forge::core::LifecycleStep;
        using forge::core::LifecycleState;
        using forge::core::Result;

        LifecycleController controller;
        std::vector<int> order;

        const std::vector<LifecycleStep> steps{
            {[&order] { order.push_back(1); return Result::success; }, [&order] { order.push_back(-1); throw std::runtime_error{"cleanup"}; }},
            {[&order] { order.push_back(2); return Result::success; }, [&order] { order.push_back(-2); }}
        };

        assert(controller.initialize(steps) == Result::success);
        assert(controller.shutdown() == Result::shutdown_failed);
        assert(controller.state() == LifecycleState::shutdown);
        assert((order == std::vector<int>{1, 2, -2, -1}));
    }

    /// @brief Verifies that a controller cannot be initialized a second time.
    void test_reinitialization_is_rejected()
    {
        using forge::core::LifecycleController;
        using forge::core::LifecycleState;
        using forge::core::Result;

        LifecycleController controller;
        assert(controller.initialize({}) == Result::success);
        assert(controller.initialize({}) == Result::invalid_state);
        assert(controller.shutdown() == Result::success);
        assert(controller.state() == LifecycleState::shutdown);
    }

    /// @brief Runs all native lifecycle contract checks.
    /// @return Zero when all assertions pass.
    int run_lifecycle_tests()
    {
        test_successful_lifecycle();
        test_initialization_rollback();
        test_reinitialization_is_rejected();
        test_shutdown_continues_after_cleanup_failure();
        return 0;
    }
}

/// @brief Executes the native Core lifecycle contract tests.
/// @return Zero when all contract checks pass.
int main()
{
    return run_lifecycle_tests();
}
