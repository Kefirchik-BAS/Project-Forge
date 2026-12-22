#include <forge/core/lifecycle.hpp>

#include <iostream>
#include <stdexcept>
#include <string_view>
#include <vector>

namespace
{
    /// @brief Reports a failed contract expectation without relying on debug-only assertions.
    /// @param condition Whether the tested contract condition holds.
    /// @param message Short diagnostic describing the failed expectation.
    /// @return True when the expectation passes.
    bool check(const bool condition, const std::string_view message)
    {
        if (!condition)
        {
            std::cerr << "FAILED: " << message << '\n';
        }

        return condition;
    }

    /// @brief Verifies successful initialization and reverse-order idempotent shutdown.
    /// @return True when every lifecycle expectation passes.
    bool test_successful_lifecycle()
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

        if (!check(controller.initialize(steps) == Result::success, "initialization succeeds")) return false;
        if (!check(controller.state() == LifecycleState::initialized, "state becomes initialized")) return false;
        if (!check(controller.shutdown() == Result::success, "shutdown succeeds")) return false;
        if (!check(controller.shutdown() == Result::success, "repeated shutdown is harmless")) return false;
        if (!check(controller.state() == LifecycleState::shutdown, "state becomes shutdown")) return false;
        return check(order == std::vector<int>{1, 2, -2, -1}, "cleanup runs in reverse order");
    }

    /// @brief Verifies that a failed initializer rolls back only previously completed steps.
    /// @return True when rollback and terminal state match the contract.
    bool test_initialization_rollback()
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

        if (!check(controller.initialize(steps) == Result::initialization_failed, "failed step aborts initialization")) return false;
        if (!check(controller.state() == LifecycleState::failed, "failed initialization enters failed state")) return false;
        if (!check(controller.shutdown() == Result::success, "shutdown after successful rollback succeeds")) return false;
        return check(order == std::vector<int>{1, 2, -1}, "only completed steps are rolled back");
    }

    /// @brief Verifies that shutdown continues after a cleanup callback throws.
    /// @return True when later callbacks run and the failure is reported.
    bool test_shutdown_continues_after_cleanup_failure()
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

        if (!check(controller.initialize(steps) == Result::success, "initialization before cleanup failure succeeds")) return false;
        if (!check(controller.shutdown() == Result::shutdown_failed, "cleanup exception is reported")) return false;
        if (!check(controller.shutdown() == Result::shutdown_failed, "repeated shutdown preserves cleanup failure")) return false;
        if (!check(controller.state() == LifecycleState::shutdown, "shutdown reaches terminal state after cleanup error")) return false;
        return check(order == std::vector<int>{1, 2, -2, -1}, "all cleanup callbacks are attempted in reverse order");
    }

    /// @brief Verifies that rollback cleanup failures remain visible on repeated shutdown.
    /// @return True when rollback failure is reported consistently.
    bool test_rollback_cleanup_failure_is_reported()
    {
        using forge::core::LifecycleController;
        using forge::core::LifecycleStep;
        using forge::core::Result;

        LifecycleController controller;
        const std::vector<LifecycleStep> steps{
            {[] { return Result::success; }, [] { throw std::runtime_error{"rollback cleanup"}; }},
            {[] { return Result::initialization_failed; }, [] {}}
        };

        if (!check(controller.initialize(steps) == Result::initialization_failed, "initializer failure is reported")) return false;
        if (!check(controller.shutdown() == Result::shutdown_failed, "rollback cleanup failure is reported")) return false;
        return check(controller.shutdown() == Result::shutdown_failed, "repeated shutdown preserves the cleanup failure result");
    }

    /// @brief Verifies that a controller cannot be initialized a second time.
    /// @return True when reinitialization is rejected.
    bool test_reinitialization_is_rejected()
    {
        using forge::core::LifecycleController;
        using forge::core::LifecycleState;
        using forge::core::Result;

        LifecycleController controller;
        if (!check(controller.initialize({}) == Result::success, "empty lifecycle initializes")) return false;
        if (!check(controller.initialize({}) == Result::invalid_state, "second initialization is rejected")) return false;
        if (!check(controller.shutdown() == Result::success, "empty lifecycle shuts down")) return false;
        return check(controller.state() == LifecycleState::shutdown, "empty lifecycle reaches shutdown state");
    }

    /// @brief Runs all native lifecycle contract checks.
    /// @return Zero when all checks pass; one when any contract expectation fails.
    int run_lifecycle_tests()
    {
        if (!test_successful_lifecycle()) return 1;
        if (!test_initialization_rollback()) return 1;
        if (!test_shutdown_continues_after_cleanup_failure()) return 1;
        if (!test_rollback_cleanup_failure_is_reported()) return 1;
        if (!test_reinitialization_is_rejected()) return 1;
        std::cout << "Project Forge Native Core lifecycle tests: PASS\n";
        return 0;
    }
}

/// @brief Executes the native Core lifecycle contract tests.
/// @return Zero when all contract checks pass; non-zero otherwise.
int main()
{
    return run_lifecycle_tests();
}
