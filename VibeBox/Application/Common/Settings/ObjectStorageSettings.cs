namespace Application.Common.Settings;

public sealed class ObjectStorageSettings
{
    public const string SectionName = "ObjectStorage";

    public string ServiceUrl { get; set; } = string.Empty;

    public string BucketName { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string Region { get; set; } = "us-east-1";

    /// <summary>Path-style URLs (endpoint/bucket/key), as RustFS and MinIO need; managed S3 services usually expect virtual-hosted style.</summary>
    public bool ForcePathStyle { get; set; } = true;
}