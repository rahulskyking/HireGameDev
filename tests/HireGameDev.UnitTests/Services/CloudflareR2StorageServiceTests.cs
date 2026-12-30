using System.Net;
using System.Reflection;
using Amazon.S3;
using Amazon.S3.Model;
using HireGameDev.Application.Abstractions.Storage;
using HireGameDev.Infrastructure.Storage;
using Xunit;

namespace HireGameDev.UnitTests.Services;

public sealed class CloudflareR2StorageServiceTests
{
    private static StorageOptions Settings() => new()
    {
        CloudflareR2 = new CloudflareR2StorageOptions
        {
            AccountId = new string('a', 32), AccessKeyId = "test-access", SecretAccessKey = "test-secret",
            PrivateBucket = "candidate-private", PublicBucket = "studio-assets"
        }
    };

    public class S3Stub : DispatchProxy
    {
        public PutObjectRequest? Put { get; private set; }
        public GetObjectRequest? Get { get; private set; }
        public DeleteObjectRequest? Delete { get; private set; }
        public bool Missing { get; set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case "PutObjectAsync": Put = (PutObjectRequest)args![0]!; return Task.FromResult(new PutObjectResponse());
                case "GetObjectAsync":
                    Get = (GetObjectRequest)args![0]!;
                    if (Missing) return Task.FromException<GetObjectResponse>(new AmazonS3Exception("missing") { StatusCode = HttpStatusCode.NotFound });
                    var result = new GetObjectResponse { ResponseStream = new MemoryStream(new byte[] { 1, 2, 3 }), LastModified = DateTime.UtcNow, ETag = "etag" };
                    result.Headers.ContentType = "image/webp";
                    return Task.FromResult(result);
                case "GetObjectMetadataAsync":
                    if (Missing) return Task.FromException<GetObjectMetadataResponse>(new AmazonS3Exception("missing") { StatusCode = HttpStatusCode.NotFound });
                    return Task.FromResult(new GetObjectMetadataResponse());
                case "DeleteObjectAsync": Delete = (DeleteObjectRequest)args![0]!; return Task.FromResult(new DeleteObjectResponse());
                case "Dispose": return null;
                default: throw new NotSupportedException(method.Name);
            }
        }
    }

    [Fact]
    public async Task UsesSeparateBucketsAndNeverGeneratesPublicUrlsForPrivateReads()
    {
        var client = DispatchProxy.Create<IAmazonS3, S3Stub>();
        var stub = (S3Stub)(object)client;
        using var storage = new CloudflareR2StorageService(Settings(), client);
        await using var upload = new MemoryStream(new byte[] { 1, 2, 3 });
        await storage.PutAsync(new FileStoragePutRequest("avatars/test.webp", upload, "image/webp", StorageVisibility.Private));
        Assert.Equal("candidate-private", stub.Put!.BucketName);
        Assert.True(stub.Put.DisablePayloadSigning); Assert.True(stub.Put.DisableDefaultChecksumValidation);
        Assert.False(stub.Put.AutoCloseStream); Assert.False(stub.Put.UseChunkEncoding);
        await using var read = await storage.OpenReadAsync("avatars/test.webp", StorageVisibility.Private);
        Assert.NotNull(read); Assert.Equal("candidate-private", stub.Get!.BucketName);
        Assert.Equal("image/webp", read!.ContentType);
        Assert.Equal("/Media/Public/logos/test.webp", storage.ResolvePublicUrl("logos/test.webp"));
        await storage.PutAsync(new FileStoragePutRequest("logos/test.webp", upload, "image/webp", StorageVisibility.Public));
        Assert.Equal("studio-assets", stub.Put!.BucketName);
        Assert.True(await storage.DeleteIfExistsAsync("logos/test.webp", StorageVisibility.Public));
        Assert.Equal("studio-assets", stub.Delete!.BucketName);
        stub.Missing = true;
        Assert.Null(await storage.OpenReadAsync("avatars/missing.webp", StorageVisibility.Private));
        Assert.False(await storage.DeleteIfExistsAsync("avatars/missing.webp", StorageVisibility.Private));
        Assert.Null(await storage.OpenReadAsync("../secret", StorageVisibility.Private));
    }

    [Fact]
    public void RequiresSeparateBucketsAndOnlyAcceptsTheAccountsHttpsEndpoint()
    {
        var settings = Settings();
        CloudflareR2StorageService.ValidateOptions(settings.CloudflareR2);
        settings.CloudflareR2.PublicBucket = settings.CloudflareR2.PrivateBucket;
        Assert.Throws<InvalidOperationException>(() => CloudflareR2StorageService.ValidateOptions(settings.CloudflareR2));
        settings.CloudflareR2.PublicBucket = "studio-assets";
        settings.CloudflareR2.ServiceUrl = "https://example.com";
        Assert.Throws<InvalidOperationException>(() => CloudflareR2StorageService.ValidateOptions(settings.CloudflareR2));
        settings.CloudflareR2.ServiceUrl = $"https://{settings.CloudflareR2.AccountId}.r2.cloudflarestorage.com";
        CloudflareR2StorageService.ValidateOptions(settings.CloudflareR2);
    }
}
