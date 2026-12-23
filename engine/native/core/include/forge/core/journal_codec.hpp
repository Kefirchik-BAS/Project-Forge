#pragma once

#include <forge/core/transaction.hpp>

#include <cstddef>
#include <cstdint>
#include <span>
#include <vector>

namespace forge::core {

/// Describes successfully decoded records and whether the byte stream ends in a torn final record.
struct JournalDecodeResult {
    std::vector<JournalEntry> entries;
    std::size_t valid_bytes{0};
    bool has_truncated_tail{false};
};

/// Encodes one bounded journal entry using the portable little-endian FJNL v1 record format.
[[nodiscard]] Result<std::vector<std::uint8_t>> encode_journal_entry(const JournalEntry& entry);

/// Decodes complete FJNL v1 records and safely reports an incomplete trailing record for recovery.
[[nodiscard]] Result<JournalDecodeResult> decode_journal_stream(std::span<const std::uint8_t> bytes);

} // namespace forge::core
