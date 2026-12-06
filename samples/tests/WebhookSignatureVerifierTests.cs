// EXCERPT, adapted from the full private Lintel solution: tests/Lintel.UnitTests/WebhookTests.cs
// The signing secret here is a throwaway fixture assembled at runtime. It is not a real credential.

using System.Security.Cryptography;
using System.Text;
using Lintel.Application.Billing;

namespace Lintel.UnitTests;

public class WebhookSignatureVerifierTests
{
    private static readonly string Secret =
        "whsec_" + Convert.ToBase64String(Encoding.UTF8.GetBytes("showcase-fixture-not-a-credential"));

    [Fact]
    public void Standard_webhooks_key_accepts_a_fresh_signature()
    {
        var (id, timestamp, payload, signature) = Signed(StandardKey(), """{"type":"subscription.active"}""");
        var ok = WebhookSignatureVerifier.TryVerify(Secret, id, timestamp, signature, payload, TimeProvider.System, 300, out var failure);
        Assert.True(ok, failure);
    }

    [Fact]
    public void Tampered_body_is_rejected()
    {
        var (id, timestamp, payload, signature) = Signed(StandardKey(), """{"type":"subscription.active"}""");
        var ok = WebhookSignatureVerifier.TryVerify(Secret, id, timestamp, signature, payload + " ", TimeProvider.System, 300, out var failure);
        Assert.False(ok);
        Assert.Equal("signature_mismatch", failure);
    }

    [Fact]
    public void Expired_timestamp_is_rejected()
    {
        var payload = "{}";
        var id = "msg_old";
        var timestamp = DateTimeOffset.UtcNow.AddHours(-2).ToUnixTimeSeconds().ToString();
        var signature = Sign(StandardKey(), id, timestamp, payload);
        var ok = WebhookSignatureVerifier.TryVerify(Secret, id, timestamp, signature, payload, TimeProvider.System, 300, out var failure);
        Assert.False(ok);
        Assert.Equal("timestamp_out_of_range", failure);
    }

    [Fact]
    public void Missing_header_is_rejected()
    {
        var ok = WebhookSignatureVerifier.TryVerify(Secret, "", "1", "v1,abc", "{}", TimeProvider.System, 300, out var failure);
        Assert.False(ok);
        Assert.Equal("missing_header", failure);
    }

    private static byte[] StandardKey() =>
        Convert.FromBase64String(Secret["whsec_".Length..]);

    private static (string Id, string Timestamp, string Payload, string Signature) Signed(byte[] key, string payload)
    {
        var id = "msg_" + Guid.NewGuid().ToString("N");
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        return (id, timestamp, payload, Sign(key, id, timestamp, payload));
    }

    private static string Sign(byte[] key, string id, string timestamp, string payload)
    {
        var mac = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{payload}"));
        return "v1," + Convert.ToBase64String(mac);
    }
}
