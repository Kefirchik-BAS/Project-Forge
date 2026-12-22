#include <forge/core/journal_codec.hpp>

#include <cstddef>
#include <cstdint>
#include <iostream>
#include <vector>

namespace {

/// Collects binary journal codec assertions and reports failures without aborting the suite.
class TestContext {
public:
    /// Records a failed assertion with a concise diagnostic.
    void expect(bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the total number of failed assertions.
    [[nodiscard]] int failures() const noexcept {
        return failures_;
    }

private:
    int failures_{0};
};

/// Creates a representative prepared-command journal entry with binary payloads.
forge::core::JournalEntry make_entry(
    std::uint64_t sequence,
    forge::core::Uuid transaction_id = forge::core::Uuid::nil()) {
    forge::core::JournalEntry entry{};
    entry.sequence = sequence;
    entry.transaction_id = transaction_id.is_nil()
        ? forge::core::Uuid::generate_v7()
        : transaction_id;
    entry.command_id = forge::core::Uuid::generate_v7();
    entry.command_type = "asset.write";
    entry.command_schema_version = 3;
    entry.event = forge::core::JournalEvent::CommandPrepared;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    entry.error_code = forge::core::ErrorCode::IoError;
    entry.command_payload = {0x00, 0x7F, 0x80, 0xFF};
    entry.rollback_data = {0x10, 0x20, 0x30};
    return entry;
}

/// Verifies portable record encoding and exact field round-trip.
void test_round_trip(TestContext& context) {
    const auto source = make_entry(1);
    const auto encoded = forge::core::encode_journal_entry(source);
    context.expect(encoded.has_value(), "A valid journal entry encodes successfully.");
    if (!encoded) {
        return;
    }

    const auto decoded = forge::core::decode_journal_stream(encoded.value());
    context.expect(decoded.has_value(), "A valid encoded journal stream decodes successfully.");
    if (!decoded || decoded.value().entries.empty()) {
        return;
    }

    const auto& actual = decoded.value().entries.front();
    context.expect(decoded.value().entries.size() == 1, "One encoded record produces one decoded entry.");
    context.expect(decoded.value().valid_bytes == encoded.value().size() &&
                       !decoded.value().has_truncated_tail,
                   "A complete stream reports all bytes as valid and no truncated tail.");
    context.expect(actual.sequence == source.sequence &&
                       actual.transaction_id == source.transaction_id &&
                       actual.command_id == source.command_id &&
                       actual.diagnostic_id == source.diagnostic_id,
                   "Journal UUIDs and sequence round-trip exactly.");
    context.expect(actual.command_type == source.command_type &&
                       actual.command_schema_version == source.command_schema_version &&
                       actual.event == source.event &&
                       actual.error_code == source.error_code,
                   "Journal command metadata and state round-trip exactly.");
    context.expect(actual.command_payload == source.command_payload &&
                       actual.rollback_data == source.rollback_data,
                   "Binary command and rollback payloads round-trip exactly.");
}

/// Verifies multiple records decode in order and a torn final record is isolated safely.
void test_stream_and_truncated_tail(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first = forge::core::encode_journal_entry(make_entry(1, transaction_id));
    const auto second = forge::core::encode_journal_entry(make_entry(2, transaction_id));
    context.expect(first.has_value() && second.has_value(), "Two valid journal records encode.");
    if (!first || !second) {
        return;
    }

    std::vector<std::uint8_t> stream = first.value();
    stream.insert(stream.end(), second.value().begin(), second.value().end());
    const auto complete = forge::core::decode_journal_stream(stream);
    context.expect(complete.has_value() && complete.value().entries.size() == 2,
                   "A concatenated stream decodes all records in append order.");
    if (complete && complete.value().entries.size() == 2) {
        context.expect(complete.value().entries[0].sequence == 1 &&
                           complete.value().entries[1].sequence == 2,
                       "Decoded stream order matches the encoded journal sequence.");
    }

    const auto duplicate_sequence = forge::core::encode_journal_entry(make_entry(1, transaction_id));
    if (duplicate_sequence) {
        std::vector<std::uint8_t> invalid_order = first.value();
        invalid_order.insert(invalid_order.end(), duplicate_sequence.value().begin(),
                             duplicate_sequence.value().end());
        const auto rejected_order = forge::core::decode_journal_stream(invalid_order);
        context.expect(!rejected_order,
                       "A journal stream with duplicate sequence numbers for one transaction is rejected.");
    }
    const auto decreasing_sequence = forge::core::encode_journal_entry(make_entry(1, transaction_id));
    if (decreasing_sequence) {
        std::vector<std::uint8_t> invalid_order = stream;
        invalid_order.insert(invalid_order.end(), decreasing_sequence.value().begin(),
                             decreasing_sequence.value().end());
        const auto rejected_order = forge::core::decode_journal_stream(invalid_order);
        context.expect(!rejected_order,
                       "A journal stream with decreasing sequence numbers for one transaction is rejected.");
    }

    const auto independent_transaction =
        forge::core::encode_journal_entry(make_entry(1, forge::core::Uuid::generate_v7()));
    if (independent_transaction) {
        std::vector<std::uint8_t> multiple_transactions = stream;
        multiple_transactions.insert(
            multiple_transactions.end(),
            independent_transaction.value().begin(),
            independent_transaction.value().end());
        const auto decoded_multiple = forge::core::decode_journal_stream(multiple_transactions);
        context.expect(decoded_multiple.has_value() && decoded_multiple.value().entries.size() == 3,
                       "Independent transactions may each begin at sequence one in the same journal.");
    }

    auto reserved_bytes = first.value();
    reserved_bytes[57] = 0x01U;
    const auto rejected_reserved = forge::core::decode_journal_stream(reserved_bytes);
    context.expect(!rejected_reserved &&
                       rejected_reserved.error().code == forge::core::ErrorCode::Unsupported,
                   "Nonzero reserved v1 bytes are rejected instead of silently ignored.");

    std::vector<std::uint8_t> torn = first.value();
    torn.insert(torn.end(), second.value().begin(), second.value().begin() + 20);
    const auto recovered = forge::core::decode_journal_stream(torn);
    context.expect(recovered.has_value() && recovered.value().entries.size() == 1,
                   "A torn trailing record preserves all preceding complete records.");
    if (recovered) {
        context.expect(recovered.value().has_truncated_tail &&
                           recovered.value().valid_bytes == first.value().size(),
                       "The decoder reports the exact valid prefix before a torn tail.");
    }
}

/// Verifies CRC corruption and oversized payloads are rejected rather than silently accepted.
void test_corruption_and_limits(TestContext& context) {
    auto encoded = forge::core::encode_journal_entry(make_entry(1));
    context.expect(encoded.has_value(), "A valid record encodes before corruption testing.");
    if (encoded) {
        auto corrupted = encoded.value();
        corrupted[90] ^= 0x01U;
        const auto decoded = forge::core::decode_journal_stream(corrupted);
        context.expect(!decoded && decoded.error().code == forge::core::ErrorCode::IoError,
                       "A record with a modified payload fails its CRC check.");
    }

    auto oversized = make_entry(2);
    oversized.command_payload.resize(forge::core::kMaximumCommandPayloadBytes + 1U, 0xAA);
    const auto rejected = forge::core::encode_journal_entry(oversized);
    context.expect(!rejected && rejected.error().code == forge::core::ErrorCode::ResourceExhausted,
                   "Encoding rejects command payloads above the one-megabyte bound.");
}

} // namespace

/// Runs the isolated codec suite and returns non-zero when any assertion fails.
int main() {
    TestContext context;
    test_round_trip(context);
    test_stream_and_truncated_tail(context);
    test_corruption_and_limits(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge journal codec tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge journal codec tests: PASS\n";
    return 0;
}
