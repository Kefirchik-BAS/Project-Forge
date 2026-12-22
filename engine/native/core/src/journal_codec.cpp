#include <forge/core/journal_codec.hpp>

#include <array>
#include <limits>
#include <string>
#include <string_view>

namespace forge::core {
namespace {

constexpr std::array<std::uint8_t, 4> kMagic{'F', 'J', 'N', 'L'};
constexpr std::uint16_t kFormatVersion = 1;
constexpr std::size_t kFixedHeaderBytes = 92;
constexpr std::size_t kChecksumBytes = 4;
constexpr std::size_t kMaximumRecordBytes =
    kFixedHeaderBytes + kChecksumBytes + 128U + 2U * kMaximumCommandPayloadBytes;

/// Appends an unsigned integer in the journal's explicit little-endian byte order.
template <typename T>
void append_little_endian(std::vector<std::uint8_t>& output, T value) {
    for (std::size_t index = 0; index < sizeof(T); ++index) {
        output.push_back(static_cast<std::uint8_t>(value & static_cast<T>(0xFFU)));
        value >>= 8U;
    }
}

/// Reads an unsigned integer from a validated little-endian byte range.
template <typename T>
[[nodiscard]] T read_little_endian(std::span<const std::uint8_t> bytes, std::size_t offset) {
    T value = 0;
    for (std::size_t index = 0; index < sizeof(T); ++index) {
        value |= static_cast<T>(bytes[offset + index]) << (index * 8U);
    }
    return value;
}

/// Calculates the standard reflected CRC-32 used to detect damaged journal records.
[[nodiscard]] std::uint32_t crc32(std::span<const std::uint8_t> bytes) noexcept {
    std::uint32_t crc = 0xFFFFFFFFU;
    for (const std::uint8_t byte : bytes) {
        crc ^= byte;
        for (int bit = 0; bit < 8; ++bit) {
            const std::uint32_t mask = 0U - (crc & 1U);
            crc = (crc >> 1U) ^ (0xEDB88320U & mask);
        }
    }
    return ~crc;
}

/// Returns whether a numeric value is one of the currently assigned journal event values.
[[nodiscard]] bool valid_event(const std::uint8_t value) noexcept {
    return value <= static_cast<std::uint8_t>(JournalEvent::TransactionRollbackFailed);
}

/// Returns whether a numeric value is one of the currently assigned Core error categories.
[[nodiscard]] bool valid_error_code(const std::uint32_t value) noexcept {
    return value >= static_cast<std::uint32_t>(ErrorCode::InvalidArgument) &&
           value <= static_cast<std::uint32_t>(ErrorCode::DependencyFailed);
}

/// Creates a stable typed error for malformed or unsupported journal data.
[[nodiscard]] Error codec_error(const ErrorCode code, const std::string_view message) {
    return Error{code, "core.transaction.journal_codec", std::string(message)};
}

} // namespace

Result<std::vector<std::uint8_t>> encode_journal_entry(const JournalEntry& entry) {
    if (entry.sequence == 0 || entry.transaction_id.is_nil()) {
        return Result<std::vector<std::uint8_t>>::failure(
            codec_error(ErrorCode::InvalidArgument, "Journal sequence and transaction UUID must be non-zero."));
    }
    if (entry.command_type.size() > 128 ||
        entry.command_payload.size() > kMaximumCommandPayloadBytes ||
        entry.rollback_data.size() > kMaximumCommandPayloadBytes) {
        return Result<std::vector<std::uint8_t>>::failure(
            codec_error(ErrorCode::ResourceExhausted, "Journal command type or payload exceeds its size limit."));
    }
    if (!valid_event(static_cast<std::uint8_t>(entry.event)) ||
        !valid_error_code(static_cast<std::uint32_t>(entry.error_code))) {
        return Result<std::vector<std::uint8_t>>::failure(
            codec_error(ErrorCode::InvalidArgument, "Journal event or error code is not recognized."));
    }

    const std::size_t record_size = kFixedHeaderBytes + entry.command_type.size() +
        entry.command_payload.size() + entry.rollback_data.size() + kChecksumBytes;
    if (record_size > kMaximumRecordBytes ||
        record_size > static_cast<std::size_t>(std::numeric_limits<std::uint32_t>::max())) {
        return Result<std::vector<std::uint8_t>>::failure(
            codec_error(ErrorCode::ResourceExhausted, "Journal record exceeds the maximum encoded size."));
    }

    std::vector<std::uint8_t> output;
    output.reserve(record_size);
    output.insert(output.end(), kMagic.begin(), kMagic.end());
    append_little_endian(output, kFormatVersion);
    append_little_endian(output, static_cast<std::uint16_t>(0));
    append_little_endian(output, static_cast<std::uint32_t>(record_size));
    append_little_endian(output, entry.sequence);
    output.insert(output.end(), entry.transaction_id.bytes().begin(), entry.transaction_id.bytes().end());
    output.insert(output.end(), entry.command_id.bytes().begin(), entry.command_id.bytes().end());
    append_little_endian(output, entry.command_schema_version);
    output.push_back(static_cast<std::uint8_t>(entry.event));
    output.insert(output.end(), 3, 0);
    append_little_endian(output, static_cast<std::uint32_t>(entry.error_code));
    output.insert(output.end(), entry.diagnostic_id.bytes().begin(), entry.diagnostic_id.bytes().end());
    append_little_endian(output, static_cast<std::uint16_t>(entry.command_type.size()));
    append_little_endian(output, static_cast<std::uint32_t>(entry.command_payload.size()));
    append_little_endian(output, static_cast<std::uint32_t>(entry.rollback_data.size()));
    output.insert(output.end(), entry.command_type.begin(), entry.command_type.end());
    output.insert(output.end(), entry.command_payload.begin(), entry.command_payload.end());
    output.insert(output.end(), entry.rollback_data.begin(), entry.rollback_data.end());

    const std::uint32_t checksum = crc32(output);
    append_little_endian(output, checksum);
    return Result<std::vector<std::uint8_t>>::success(std::move(output));
}

Result<JournalDecodeResult> decode_journal_stream(const std::span<const std::uint8_t> bytes) {
    JournalDecodeResult decoded{};
    std::size_t offset = 0;

    while (offset < bytes.size()) {
        const std::size_t remaining = bytes.size() - offset;
        if (remaining < kFixedHeaderBytes) {
            decoded.has_truncated_tail = true;
            break;
        }

        const auto record = bytes.subspan(offset);
        for (std::size_t index = 0; index < kMagic.size(); ++index) {
            if (record[index] != kMagic[index]) {
                return Result<JournalDecodeResult>::failure(
                    codec_error(ErrorCode::IoError, "Journal record magic is invalid."));
            }
        }

        const std::uint16_t version = read_little_endian<std::uint16_t>(record, 4);
        const std::uint16_t flags = read_little_endian<std::uint16_t>(record, 6);
        const std::uint32_t record_size = read_little_endian<std::uint32_t>(record, 8);
        if (version != kFormatVersion || flags != 0) {
            return Result<JournalDecodeResult>::failure(
                codec_error(ErrorCode::Unsupported, "Journal format version or flags are unsupported."));
        }
        if (record_size < kFixedHeaderBytes + kChecksumBytes || record_size > kMaximumRecordBytes) {
            return Result<JournalDecodeResult>::failure(
                codec_error(ErrorCode::IoError, "Journal record length is outside the permitted range."));
        }
        if (remaining < record_size) {
            decoded.has_truncated_tail = true;
            break;
        }

        const auto complete_record = record.first(record_size);
        const std::uint32_t stored_checksum =
            read_little_endian<std::uint32_t>(complete_record, record_size - kChecksumBytes);
        const std::uint32_t actual_checksum =
            crc32(complete_record.first(record_size - kChecksumBytes));
        if (stored_checksum != actual_checksum) {
            return Result<JournalDecodeResult>::failure(
                codec_error(ErrorCode::IoError, "Journal record checksum does not match."));
        }

        const std::uint16_t type_size = read_little_endian<std::uint16_t>(complete_record, 84);
        const std::uint32_t payload_size = read_little_endian<std::uint32_t>(complete_record, 86);
        const std::uint32_t rollback_size = read_little_endian<std::uint32_t>(complete_record, 90);
        const std::uint64_t expected_size = static_cast<std::uint64_t>(kFixedHeaderBytes) +
            type_size + payload_size + rollback_size + kChecksumBytes;
        if (type_size > 128 || payload_size > kMaximumCommandPayloadBytes ||
            rollback_size > kMaximumCommandPayloadBytes || expected_size != record_size) {
            return Result<JournalDecodeResult>::failure(
                codec_error(ErrorCode::IoError, "Journal record field lengths are inconsistent or oversized."));
        }

        const std::uint8_t event_value = complete_record[56];
        const std::uint32_t error_value = read_little_endian<std::uint32_t>(complete_record, 60);
        const std::uint64_t sequence = read_little_endian<std::uint64_t>(complete_record, 12);
        if (sequence == 0 || !valid_event(event_value) || !valid_error_code(error_value)) {
            return Result<JournalDecodeResult>::failure(
                codec_error(ErrorCode::IoError, "Journal record contains an invalid sequence, event or error code."));
        }

        JournalEntry entry{};
        entry.sequence = sequence;
        std::array<std::uint8_t, 16> transaction_bytes{};
        std::array<std::uint8_t, 16> command_bytes{};
        std::array<std::uint8_t, 16> diagnostic_bytes{};
        for (std::size_t index = 0; index < 16; ++index) {
            transaction_bytes[index] = complete_record[20 + index];
            command_bytes[index] = complete_record[36 + index];
            diagnostic_bytes[index] = complete_record[64 + index];
        }
        const auto transaction_uuid = Uuid::parse(
            std::string_view(reinterpret_cast<const char*>(complete_record.data() + 20), 36));
        (void)transaction_uuid;

        // UUIDs are copied as fixed network-order bytes; no host GUID layout is involved.
        entry.transaction_id = Uuid::nil();
        entry.command_id = Uuid::nil();
        entry.diagnostic_id = Uuid::nil();
        entry.command_schema_version = read_little_endian<std::uint32_t>(complete_record, 52);
        entry.event = static_cast<JournalEvent>(event_value);
        entry.error_code = static_cast<ErrorCode>(error_value);

        // Reconstruct UUID values through canonical text to keep Uuid construction private.
        const auto make_uuid = [](const std::array<std::uint8_t, 16>& value) {
            constexpr char digits[] = "0123456789abcdef";
            std::string text;
            text.reserve(36);
            for (std::size_t index = 0; index < value.size(); ++index) {
                if (index == 4 || index == 6 || index == 8 || index == 10) {
                    text.push_back('-');
                }
                text.push_back(digits[value[index] >> 4U]);
                text.push_back(digits[value[index] & 0x0FU]);
            }
            return Uuid::parse(text);
        };
        const auto transaction_id = make_uuid(transaction_bytes);
        const auto command_id = make_uuid(command_bytes);
        const auto diagnostic_id = make_uuid(diagnostic_bytes);
        if (!transaction_id || !command_id || !diagnostic_id || transaction_id.value().is_nil()) {
            return Result<JournalDecodeResult>::failure(
                codec_error(ErrorCode::IoError, "Journal record contains an invalid UUID."));
        }
        entry.transaction_id = transaction_id.value();
        entry.command_id = command_id.value();
        entry.diagnostic_id = diagnostic_id.value();

        std::size_t data_offset = kFixedHeaderBytes;
        entry.command_type.assign(
            reinterpret_cast<const char*>(complete_record.data() + data_offset), type_size);
        data_offset += type_size;
        entry.command_payload.assign(
            complete_record.begin() + static_cast<std::ptrdiff_t>(data_offset),
            complete_record.begin() + static_cast<std::ptrdiff_t>(data_offset + payload_size));
        data_offset += payload_size;
        entry.rollback_data.assign(
            complete_record.begin() + static_cast<std::ptrdiff_t>(data_offset),
            complete_record.begin() + static_cast<std::ptrdiff_t>(data_offset + rollback_size));

        decoded.entries.push_back(std::move(entry));
        offset += record_size;
    }

    decoded.valid_bytes = offset;
    return Result<JournalDecodeResult>::success(std::move(decoded));
}

} // namespace forge::core
