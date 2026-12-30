using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using HireGameDev.Application.Abstractions.Storage;
using HireGameDev.Domain.Rules;
using Microsoft.Extensions.Options;

namespace HireGameDev.Infrastructure.Storage;

/// <summary>R2 storage with isolated buckets. Neither bucket needs anonymous access.</summary>
public sealed class CloudflareR2StorageService : IFileStorageService, IDisposable
{
    private readonly IAmazonS3 _client;
    private readonly string _privateBucket;
    private readonly string _publicBucket;
    private readonly string _publicRoute;

    public CloudflareR2StorageService(IOptions<StorageOptions> options)
        : this(options.Value, CreateClient(options.Value.CloudflareR2)) { }

    internal CloudflareR2StorageService(StorageOptions settings, IAmazonS3 client)
    {
        ValidateOptions(settings.CloudflareR2);
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _privateBucket = settings.CloudflareR2.PrivateBucket.Trim();
        _publicBucket = settings.CloudflareR2.PublicBucket.Trim();
        // Public objects go through the existing app route, not an anonymous R2 bucket.
        _publicRoute = "/Media/Public";
    }

    private static IAmazonS3 CreateClient(CloudflareR2StorageOptions r2)
    {
        ValidateOptions(r2);
        var endpoint = $"https://{r2.AccountId.Trim().ToLowerInvariant()}.r2.cloudflarestorage.com";
        return new AmazonS3Client(new BasicAWSCredentials(r2.AccessKeyId.Trim(), r2.SecretAccessKey.Trim()),
            new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "auto" });
    }

    public string ProviderName => "CloudflareR2";

    internal static void ValidateOptions(CloudflareR2StorageOptions? options)
    {
        if (options is null || string.IsNullOrWhiteSpace(options.AccountId) ||
            options.AccountId.Trim().Length != 32 || !options.AccountId.Trim().All(Uri.IsHexDigit) ||
            string.IsNullOrWhiteSpace(options.AccessKeyId) || string.IsNullOrWhiteSpace(options.SecretAccessKey) ||
            string.IsNullOrWhiteSpace(options.PrivateBucket) || string.IsNullOrWhiteSpace(options.PublicBucket) ||
            string.Equals(options.PrivateBucket.Trim(), options.PublicBucket.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cloudflare R2 requires a valid account ID, access key, secret key, and two distinct bucket names. Configure them in protected server settings.");

        var expected = $"https://{options.AccountId.Trim()}.r2.cloudflarestorage.com";
        if (!string.IsNullOrWhiteSpace(options.ServiceUrl) &&
            !string.Equals(options.ServiceUrl.Trim().TrimEnd('/'), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Storage:CloudflareR2:ServiceUrl must be the HTTPS R2 endpoint for the configured account.");
    }

    private string Bucket(StorageVisibility visibility) => visibility switch
    {
        StorageVisibility.Private => _privateBucket,
        StorageVisibility.Public => _publicBucket,
        _ => throw new ArgumentOutOfRangeException(nameof(visibility))
    };

    public async Task PutAsync(FileStoragePutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Content);
        if (!ObjectKeyRules.TryNormalize(request.ObjectKey, out var key, out var error))
            throw new ArgumentException(error ?? "Invalid object key.", nameof(request));
        var put = new PutObjectRequest
        {
            BucketName = Bucket(request.Visibility), Key = key, InputStream = request.Content,
            ContentType = request.ContentType, AutoCloseStream = false, AutoResetStreamPosition = false, UseChunkEncoding = false,
            DisablePayloadSigning = true, DisableDefaultChecksumValidation = true
        };
        if (!string.IsNullOrWhiteSpace(request.CacheControl)) put.Headers.CacheControl = request.CacheControl;
        await _client.PutObjectAsync(put, cancellationToken);
    }

    public async Task<StoredObjectReadResult?> OpenReadAsync(string objectKey, StorageVisibility visibility, CancellationToken cancellationToken = default)
    {
        if (!ObjectKeyRules.TryNormalize(objectKey, out var key, out _)) return null;
        try
        {
            var response = await _client.GetObjectAsync(new GetObjectRequest { BucketName = Bucket(visibility), Key = key }, cancellationToken);
            return new StoredObjectReadResult(new ResponseStream(response), response.Headers.ContentType ?? "application/octet-stream",
                response.ContentLength >= 0 ? response.ContentLength : null, response.ETag,
                response.LastModified == default ? null : new DateTimeOffset(response.LastModified.ToUniversalTime()));
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task<bool> DeleteIfExistsAsync(string objectKey, StorageVisibility visibility, CancellationToken cancellationToken = default)
    {
        if (!ObjectKeyRules.TryNormalize(objectKey, out var key, out _)) return false;
        var bucket = Bucket(visibility);
        try
        {
            await _client.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = bucket, Key = key }, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return false; }
        await _client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = bucket, Key = key }, cancellationToken);
        return true;
    }

    public string ResolvePublicUrl(string objectKey)
    {
        if (!ObjectKeyRules.TryNormalize(objectKey, out var key, out var error))
            throw new ArgumentException(error ?? "Invalid object key.", nameof(objectKey));
        return $"{_publicRoute}/{key}";
    }

    public void Dispose() => _client.Dispose();

    // ASP.NET disposes the returned stream after sending the response; disposing it must
    // also dispose the SDK response and its underlying HTTP connection.
    private sealed class ResponseStream(GetObjectResponse response) : Stream
    {
        private Stream Inner => response.ResponseStream;
        public override bool CanRead => Inner.CanRead;
        public override bool CanSeek => Inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => Inner.Length;
        public override long Position { get => Inner.Position; set => Inner.Position = value; }
        public override void Flush() => Inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => Inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => Inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => Inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) response.Dispose(); base.Dispose(disposing); }
        public override ValueTask DisposeAsync() { response.Dispose(); GC.SuppressFinalize(this); return ValueTask.CompletedTask; }
    }
}
