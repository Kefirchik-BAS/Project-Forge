#pragma once

#include <cstdint>
#include <string>

namespace forge::core {

/// Identifies stable, locale-independent failure categories returned by Core services.
enum class ErrorCode : std::uint32_t {
    InvalidArgument = 1,
    InvalidState = 2,
    AlreadyExists = 3,
    NotFound = 4,
    OutOfMemory = 5,
    IoError = 6,
    Cancelled = 7,
    Timeout = 8,
    Unsupported = 9,
    InternalError = 10,
    QueueFull = 11,
    ResourceExhausted = 12,
    DependencyFailed = 13
};

/// Carries a stable error category and safe diagnostic context without throwing across APIs.
struct Error {
    ErrorCode code{ErrorCode::InternalError};
    std::string subsystem;
    std::string message;
};

} // namespace forge::core
