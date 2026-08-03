using System.Globalization;
using System.Text;
using System.Text.Json;
//Antes de firmar, convertimos la licencia a un JSON canonico.
//Esto evita que dos JSON equivalentes pero escritos diferente generen firmas diferentes.
namespace LicenseValidator.Core;

public static class CanonicalJson
{
    public static byte[] SerializeLicensePayload(LicensePayload payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", payload.SchemaVersion);
            writer.WriteString("licenseId", payload.LicenseId.ToString("D"));
            writer.WriteString("licenseNumber", payload.LicenseNumber);
            if (payload.DisplayName is null) writer.WriteNull("displayName");
            else writer.WriteString("displayName", payload.DisplayName);
            writer.WriteString("customerId", payload.CustomerId.ToString("D"));
            writer.WriteString("assignedUserId", payload.AssignedUserId.ToString("D"));
            writer.WriteString("productCode", payload.ProductCode);
            writer.WriteString("planCode", payload.PlanCode);
            writer.WriteString("issuedAt", FormatUtc(payload.IssuedAt));
            writer.WriteString("notBefore", FormatUtc(payload.NotBefore));
            if (payload.ExpiresAt is null) writer.WriteNull("expiresAt");
            else writer.WriteString("expiresAt", FormatUtc(payload.ExpiresAt.Value));
            writer.WriteNumber("maxDevices", payload.MaxDevices);
            writer.WritePropertyName("features");
            writer.WriteStartArray();
            foreach (var feature in payload.Features.OrderBy(x => x.Code, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("code", feature.Code);
                if (feature.Limit is null) writer.WriteNull("limit");
                else writer.WriteNumber("limit", feature.Limit.Value);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            if (payload.RedirectTemplate is null) writer.WriteNull("redirectTemplate");
            else writer.WriteString("redirectTemplate", payload.RedirectTemplate);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static byte[] SerializeRevocationPayload(RevocationPayload payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", payload.SchemaVersion);
            writer.WriteNumber("sequenceNumber", payload.SequenceNumber);
            writer.WriteString("generatedAt", FormatUtc(payload.GeneratedAt));
            writer.WriteString("validUntil", FormatUtc(payload.ValidUntil));
            writer.WritePropertyName("revokedLicenseNumbers");
            writer.WriteStartArray();
            foreach (var number in payload.RevokedLicenseNumbers.OrderBy(x => x, StringComparer.Ordinal))
                writer.WriteStringValue(number);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static byte[] SerializeActivationReceiptPayload(ActivationReceiptPayload payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", payload.SchemaVersion);
            writer.WriteString("licenseId", payload.LicenseId.ToString("D"));
            writer.WriteString("licenseNumber", payload.LicenseNumber);
            writer.WriteString("deviceFingerprint", payload.DeviceFingerprint);
            writer.WriteString("issuedAt", FormatUtc(payload.IssuedAt));
            writer.WriteString("validUntil", FormatUtc(payload.ValidUntil));
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static string SerializeDocument(SignedLicenseDocument document) =>
        JsonSerializer.Serialize(document, JsonOptions);

    public static string SerializeTrustBundle(TrustBundle bundle) =>
        JsonSerializer.Serialize(bundle, JsonOptions);

    public static string SerializeRevocationPackage(SignedRevocationPackage package) =>
        JsonSerializer.Serialize(package, JsonOptions);

    public static string SerializeActivationReceipt(SignedActivationReceipt receipt) =>
        JsonSerializer.Serialize(receipt, JsonOptions);

    public static SignedLicenseDocument DeserializeDocument(string json) =>
        JsonSerializer.Deserialize<SignedLicenseDocument>(json, JsonOptions)
        ?? throw new InvalidDataException("El documento de licencia está vacío.");

    public static LicensePayload DeserializeLicensePayload(string json) =>
        JsonSerializer.Deserialize<LicensePayload>(json, JsonOptions)
        ?? throw new InvalidDataException("El payload de licencia está vacío.");

    public static TrustBundle DeserializeTrustBundle(string json) =>
        JsonSerializer.Deserialize<TrustBundle>(json, JsonOptions)
        ?? throw new InvalidDataException("El paquete de confianza está vacío.");

    public static SignedRevocationPackage DeserializeRevocationPackage(string json) =>
        JsonSerializer.Deserialize<SignedRevocationPackage>(json, JsonOptions)
        ?? throw new InvalidDataException("El paquete de revocación está vacío.");

    public static SignedActivationReceipt DeserializeActivationReceipt(string json) =>
        JsonSerializer.Deserialize<SignedActivationReceipt>(json, JsonOptions)
        ?? throw new InvalidDataException("El recibo de activación está vacío.");

    public static RevocationPayload DeserializeRevocationPayload(string json) =>
        JsonSerializer.Deserialize<RevocationPayload>(json, JsonOptions)
        ?? throw new InvalidDataException("El payload de revocación está vacío.");

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}
