#pragma once

#include <forge/core/error.hpp>
#include <forge/core/logger.hpp>
#include <forge/core/result.hpp>

#include <algorithm>
#include <array>
#include <cstddef>
#include <cstdint>
#include <deque>
#include <exception>
#include <functional>
#include <memory>
#include <mutex>
#include <new>
#include <string>
#include <string_view>
#include <typeindex>
#include <type_traits>
#include <unordered_map>
#include <utility>
#include <vector>

namespace forge::core {

/// Supplies the stable event name and schema version for each event type used with EventBus.
template <typename TEvent>
struct EventTraits;

/// Provides typed synchronous dispatch and a bounded FIFO queue for deferred event delivery.
class EventBus {
private:
    struct Subscriber {
        std::uint64_t id;
        std::string type_name;
        std::uint32_t version;
        bool critical;
        std::function<void(const void*)> callback;
    };

    struct State {
        /// Creates shared dispatch state and clamps the asynchronous queue capacity to at least one.
        State(Logger& log, std::size_t queue_capacity)
            : logger(&log), async_capacity(std::max<std::size_t>(queue_capacity, 1)) {}

        Logger* logger;
        const std::size_t async_capacity;
        mutable std::mutex mutex;
        std::mutex dispatch_mutex;
        std::mutex drain_mutex;
        std::unordered_map<std::type_index, std::vector<Subscriber>> subscribers;
        std::deque<std::function<Result<void>()>> async_queue;
        std::uint64_t next_subscription_id{1};
    };

public:
    /// Represents one RAII subscription; destroying or resetting it removes that subscriber.
    class Subscription {
    public:
        /// Creates an empty subscription token that owns no registration.
        Subscription() = default;

        /// Removes the registration when the token is destroyed.
        ~Subscription() {
            reset();
        }

        /// Transfers registration ownership from another token without duplicating the subscription.
        Subscription(Subscription&& other) noexcept
            : state_(std::move(other.state_)),
              event_type_(other.event_type_),
              id_(std::exchange(other.id_, 0)) {}

        /// Removes the current registration before taking ownership of another token.
        Subscription& operator=(Subscription&& other) noexcept {
            if (this != &other) {
                reset();
                state_ = std::move(other.state_);
                event_type_ = other.event_type_;
                id_ = std::exchange(other.id_, 0);
            }
            return *this;
        }

        /// Prevents accidental duplicate ownership of a single subscription registration.
        Subscription(const Subscription&) = delete;

        /// Prevents accidental copy assignment of a single subscription registration.
        Subscription& operator=(const Subscription&) = delete;

        /// Removes the registration from future snapshots; an already copied in-flight callback may finish.
        void reset() noexcept {
            if (id_ == 0) {
                return;
            }

            if (const auto state = state_.lock()) {
                try {
                    std::lock_guard<std::mutex> lock(state->mutex);
                    const auto found = state->subscribers.find(event_type_);
                    if (found != state->subscribers.end()) {
                        auto& entries = found->second;
                        entries.erase(
                            std::remove_if(entries.begin(), entries.end(),
                                           [id = id_](const Subscriber& subscriber) {
                                               return subscriber.id == id;
                                           }),
                            entries.end());
                        if (entries.empty()) {
                            state->subscribers.erase(found);
                        }
                    }
                } catch (...) {
                    // A destructor cannot propagate synchronization failures.
                }
            }

            id_ = 0;
            state_.reset();
        }

        /// Reports whether this token currently owns a registration identifier.
        [[nodiscard]] bool active() const noexcept {
            return id_ != 0 && !state_.expired();
        }

    private:
        friend class EventBus;

        /// Binds a subscription token to one event type and registration identifier.
        Subscription(std::weak_ptr<State> state, std::type_index event_type, std::uint64_t id)
            : state_(std::move(state)), event_type_(event_type), id_(id) {}

        std::weak_ptr<State> state_;
        std::type_index event_type_{typeid(void)};
        std::uint64_t id_{0};
    };

    /// Creates an event bus; the injected Logger must outlive the bus and its active dispatches.
    explicit EventBus(Logger& logger, std::size_t async_queue_capacity = 1024)
        : state_(std::make_shared<State>(logger, async_queue_capacity)) {}

    /// Prevents accidental shared ownership semantics for a bus with mutable dispatch state.
    EventBus(const EventBus&) = delete;

    /// Prevents accidental copy assignment of a bus with mutable dispatch state.
    EventBus& operator=(const EventBus&) = delete;

    /// Prevents a moved-from bus from exposing an invalid dispatch state.
    EventBus(EventBus&&) = delete;

    /// Prevents move assignment from invalidating the destination's active subscriptions.
    EventBus& operator=(EventBus&&) = delete;

    /// Registers a typed callback and returns a move-only token that controls its lifetime.
    template <typename TEvent>
    [[nodiscard]] Result<Subscription> subscribe(
        std::function<void(const TEvent&)> callback,
        bool critical = false) {
        static_assert(requires {
            EventTraits<TEvent>::type_name;
            EventTraits<TEvent>::version;
        }, "Every event type must specialize EventTraits with type_name and version.");

        const std::string_view event_name = EventTraits<TEvent>::type_name;
        if (!callback || event_name.empty() || event_name.size() > 128 || EventTraits<TEvent>::version == 0) {
            return Result<Subscription>::failure(
                Error{ErrorCode::InvalidArgument, "core.events",
                      "Event subscription requires a callback, stable type name and non-zero version."});
        }

        const std::type_index event_type(typeid(TEvent));
        try {
            std::lock_guard<std::mutex> lock(state_->mutex);
            if (state_->next_subscription_id == 0) {
                return Result<Subscription>::failure(
                    Error{ErrorCode::ResourceExhausted, "core.events",
                          "The EventBus subscription identifier space is exhausted."});
            }

            const std::uint64_t id = state_->next_subscription_id;
            state_->subscribers[event_type].push_back(Subscriber{
                id,
                std::string(event_name),
                EventTraits<TEvent>::version,
                critical,
                [handler = std::move(callback)](const void* event) {
                    handler(*static_cast<const TEvent*>(event));
                }
            });
            ++state_->next_subscription_id;

            return Result<Subscription>::success(Subscription(state_, event_type, id));
        } catch (const std::bad_alloc&) {
            return Result<Subscription>::failure(
                Error{ErrorCode::OutOfMemory, "core.events",
                      "EventBus could not allocate subscription storage."});
        }
    }

    /// Dispatches an event synchronously; handlers are serialized and reentrant dispatch is rejected.
    template <typename TEvent>
    [[nodiscard]] Result<void> publish(const TEvent& event) {
        return dispatch_event<TEvent>(state_, event);
    }

    /// Queues a copyable event for bounded FIFO delivery during a later drain call.
    template <typename TEvent>
    [[nodiscard]] Result<void> enqueue(TEvent event) {
        static_assert(std::is_copy_constructible_v<TEvent>,
                      "Asynchronous EventBus events must be copy constructible.");

        const std::weak_ptr<State> weak_state = state_;
        std::lock_guard<std::mutex> lock(state_->mutex);
        if (state_->async_queue.size() >= state_->async_capacity) {
            return Result<void>::failure(
                Error{ErrorCode::QueueFull, "core.events",
                      "The bounded asynchronous event queue is full."});
        }

        try {
            state_->async_queue.emplace_back(
                [weak_state, event = std::move(event)]() mutable -> Result<void> {
                    const auto state = weak_state.lock();
                    if (!state) {
                        return Result<void>::failure(
                            Error{ErrorCode::InvalidState, "core.events",
                                  "The EventBus was destroyed before the queued event was dispatched."});
                    }
                    return dispatch_event<TEvent>(state, event);
                });
        } catch (const std::bad_alloc&) {
            return Result<void>::failure(
                Error{ErrorCode::OutOfMemory, "core.events",
                      "EventBus could not allocate deferred event storage."});
        }
        return Result<void>::success();
    }

    /// Dispatches up to max_events queued events and reports the first critical handler failure.
    [[nodiscard]] Result<std::size_t> drain(std::size_t max_events) {
        if (is_dispatching(state_.get())) {
            return Result<std::size_t>::failure(
                Error{ErrorCode::InvalidState, "core.events",
                      "An asynchronous queue cannot be drained reentrantly from an event callback."});
        }

        // Serialize drain callers so two consumers cannot dispatch popped FIFO entries out of order.
        std::unique_lock<std::mutex> drain_lock(state_->drain_mutex);
        std::size_t processed = 0;
        bool has_failure = false;
        Error first_failure{};

        while (processed < max_events) {
            std::function<Result<void>()> task;
            {
                std::lock_guard<std::mutex> lock(state_->mutex);
                if (state_->async_queue.empty()) {
                    break;
                }
                task = std::move(state_->async_queue.front());
                state_->async_queue.pop_front();
            }

            Result<void> result = Result<void>::success();
            try {
                result = task();
            } catch (const std::exception& exception) {
                result = Result<void>::failure(
                    Error{ErrorCode::InternalError, "core.events", exception.what()});
            } catch (...) {
                result = Result<void>::failure(
                    Error{ErrorCode::InternalError, "core.events", "Unknown queued dispatch exception."});
            }

            ++processed;
            if (!result && !has_failure) {
                first_failure = result.error();
                has_failure = true;
            }
        }

        if (has_failure) {
            return Result<std::size_t>::failure(std::move(first_failure));
        }
        return Result<std::size_t>::success(processed);
    }

    /// Returns the number of events waiting in the bounded asynchronous FIFO queue.
    [[nodiscard]] std::size_t pending_async_count() const {
        std::lock_guard<std::mutex> lock(state_->mutex);
        return state_->async_queue.size();
    }

private:
    static constexpr std::size_t kMaxDispatchDepth = 32;
    inline static thread_local std::array<const void*, kMaxDispatchDepth> active_states_{};
    inline static thread_local std::size_t active_depth_{0};

    /// Reports whether the current thread is already dispatching this EventBus state.
    [[nodiscard]] static bool is_dispatching(const void* state) noexcept {
        for (std::size_t index = 0; index < active_depth_; ++index) {
            if (active_states_[index] == state) {
                return true;
            }
        }
        return false;
    }

    /// Restores the thread-local dispatch stack after a callback sequence completes.
    class DispatchScope {
    public:
        /// Pushes the active EventBus state after the caller has checked reentrancy and depth.
        explicit DispatchScope(const void* state) noexcept {
            active_states_[active_depth_++] = state;
        }

        /// Pops the active EventBus state even when a callback exits through an exception.
        ~DispatchScope() {
            active_states_[--active_depth_] = nullptr;
        }
    };

    /// Copies the subscriber snapshot, serializes callbacks and isolates handler exceptions.
    template <typename TEvent>
    [[nodiscard]] static Result<void> dispatch_event(
        const std::shared_ptr<State>& state,
        const TEvent& event) {
        static_assert(requires {
            EventTraits<TEvent>::type_name;
            EventTraits<TEvent>::version;
        }, "Every event type must specialize EventTraits with type_name and version.");

        if (is_dispatching(state.get())) {
            return Result<void>::failure(
                Error{ErrorCode::InvalidState, "core.events",
                      "Reentrant synchronous event dispatch is not permitted."});
        }
        if (active_depth_ >= kMaxDispatchDepth) {
            return Result<void>::failure(
                Error{ErrorCode::InvalidState, "core.events",
                      "The maximum nested EventBus dispatch depth was exceeded."});
        }

        std::unique_lock<std::mutex> dispatch_lock(state->dispatch_mutex);
        DispatchScope dispatch_scope(state.get());

        std::vector<Subscriber> subscribers;
        try {
            std::lock_guard<std::mutex> lock(state->mutex);
            const auto found = state->subscribers.find(std::type_index(typeid(TEvent)));
            if (found == state->subscribers.end()) {
                return Result<void>::success();
            }
            subscribers = found->second;
        } catch (const std::bad_alloc&) {
            return Result<void>::failure(
                Error{ErrorCode::OutOfMemory, "core.events",
                      "EventBus could not allocate a subscriber dispatch snapshot."});
        }

        bool has_critical_failure = false;
        Error first_critical_failure{};
        for (const Subscriber& subscriber : subscribers) {
            try {
                subscriber.callback(&event);
            } catch (const std::exception& exception) {
                const std::string message =
                    subscriber.type_name + " v" + std::to_string(subscriber.version) +
                    " subscriber threw: " + exception.what();
                try {
                    state->logger->write(LogLevel::Error, "core.events",
                                         "event.handler_exception", message);
                } catch (...) {
                    // Logging failure must not prevent remaining event subscribers from running.
                }
                if (subscriber.critical && !has_critical_failure) {
                    first_critical_failure = Error{
                        ErrorCode::InternalError, "core.events", message
                    };
                    has_critical_failure = true;
                }
            } catch (...) {
                const std::string message =
                    subscriber.type_name + " v" + std::to_string(subscriber.version) +
                    " subscriber threw an unknown exception.";
                try {
                    state->logger->write(LogLevel::Error, "core.events",
                                         "event.handler_exception", message);
                } catch (...) {
                    // Logging failure must not prevent remaining event subscribers from running.
                }
                if (subscriber.critical && !has_critical_failure) {
                    first_critical_failure = Error{
                        ErrorCode::InternalError, "core.events", message
                    };
                    has_critical_failure = true;
                }
            }
        }

        if (has_critical_failure) {
            return Result<void>::failure(std::move(first_critical_failure));
        }
        return Result<void>::success();
    }

    std::shared_ptr<State> state_;
};

} // namespace forge::core
