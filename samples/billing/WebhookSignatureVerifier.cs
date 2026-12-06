// EXCERPT (unchanged body) from the full private Lintel solution: src/Lintel.Application/Billing/WebhookSignatureVerifier.cs
// Pure function, no I/O: easy to unit test (see samples/tests/WebhookSignatureVerifierTests.cs).

using System.Security.Cryptography;
using System.Text;

namespace Lintel.Application.Billing;

/// <summary>
/// Verifies Polar webhook signatures.
/// Secrets issued on or after 8 September 2026 use Standard Webhooks
/// (HMAC key is the base64 payload of the whsec_ prefix).
/// Older secrets use Polar HMAC (HMAC key is the UTF-8 bytes of the full secret).
/// A signature is accepted when either key matches. Comparison is constant-time.
/// </summary>
public static class WebhookSignatureVerifier
{
    public static bool TryVerify(
        string secret,
        string? webhookId,
        string? webhookTimestamp,
        string? webhookSignature,
        string payload,
        TimeProvider time,
        int toleranceSeconds,
        out string failure)
    {
        failure = "";
        if (string.IsNullOrWhiteSpace(secret))
        {
            failure = "missing_secret";
            return false;
        }

        if (string.IsNullOrWhiteSpace(webhookId) || string.IsNullOrWhiteSpace(webhookTimestamp) || string.IsNullOrWhiteSpace(webhookSignature))
        {
            failure = "missing_header";
            return false;
        }

        if (!long.TryParse(webhookTimestamp, out var unixSeconds))
        {
            failure = "bad_timestamp";
            return false;
        }

        var now = time.GetUtcNow().ToUnixTimeSeconds();
        if (Math.Abs(now - unixSeconds) > toleranceSeconds)
        {
            failure = "timestamp_out_of_range";
            return false;
        }

        var signed = Encoding.UTF8.GetBytes($"{webhookId}.{webhookTimestamp}.{payload}");
        foreach (var key in CandidateKeys(secret))
        {
            var mac = HMACSHA256.HashData(key, signed);
            var expected = Convert.ToBase64String(mac);
            foreach (var presented in SplitSignatures(webhookSignature))
            {
                var presentedBytes = Encoding.UTF8.GetBytes(presented);
                var expectedBytes = Encoding.UTF8.GetBytes(expected);
                if (presentedBytes.Length == expectedBytes.Length &&
                    CryptographicOperations.FixedTimeEquals(presentedBytes, expectedBytes))
                {
                    return true;
                }
            }
        }

        failure = "signature_mismatch";
        return false;
    }

    public static IReadOnlyList<byte[]> CandidateKeys(string secret)
    {
        var keys = new List<byte[]> { Encoding.UTF8.GetBytes(secret) };
        const string prefix = "whsec_";
        if (secret.StartsWith(prefix, StringComparison.Ordinal))
        {
            try
            {
                keys.Add(Convert.FromBase64String(PadBase64(secret[prefix.Length..])));
            }
            catch (FormatException)
            {
                // Legacy secrets are not valid base64. The UTF-8 key above still applies.
            }
        }

        return keys;
    }

    private static IEnumerable<string> SplitSignatures(string header)
    {
        foreach (var part in header.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            const string version = "v1,";
            if (part.StartsWith(version, StringComparison.Ordinal) && part.Length > version.Length)
            {
                yield return part[version.Length..];
            }
        }
    }

    private static string PadBase64(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        var remainder = normalized.Length % 4;
        if (remainder == 2)
        {
            return normalized + "==";
        }

        if (remainder == 3)
        {
            return normalized + "=";
        }

        if (remainder == 1)
        {
            throw new FormatException("Invalid base64 length.");
        }

        return normalized;
    }
}
