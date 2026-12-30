using System.Text.Json;
using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Abstractions.Storage;
using HireGameDev.Application.Features.Candidates;
using HireGameDev.Domain.Entities;
using HireGameDev.Infrastructure.Identity;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HireGameDev.UnitTests.Services;

public sealed class PublicPortfolioServiceTests
{
    private sealed class Clock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
    private sealed class Storage : IFileStorageService
    {
        public string ProviderName => "test";
        public int Reads { get; private set; }
        public Task PutAsync(FileStoragePutRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> DeleteIfExistsAsync(string objectKey, StorageVisibility visibility, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public string ResolvePublicUrl(string objectKey) => throw new NotSupportedException();
        public Task<StoredObjectReadResult?> OpenReadAsync(string objectKey, StorageVisibility visibility, CancellationToken cancellationToken = default)
        {
            Assert.Equal(StorageVisibility.Private, visibility); Reads++;
            return Task.FromResult<StoredObjectReadResult?>(new StoredObjectReadResult(new MemoryStream([1]), "image/png", 1, null, null));
        }
    }

    [Fact]
    public async Task OptInSelectionNdaPhotoRevocationAndAccountStatusAreEnforced()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new AppDbContext(options, new Clock());
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "candidate", IsActive = true };
        var city = new City { Id = 1, Name = "Private City", Slug = "city", State = "State", StateCode = "ST" };
        var profile = new CandidateProfile { Id = Guid.NewGuid(), UserId = user.Id, CityId = city.Id, FullName = "Example Person", Headline = "Private headline", Bio = "Private biography", Phone = "+12345678901", PhotoPath = "avatars/private.png", CurrentCtcLpa = 42 };
        db.Users.Add(user); db.Cities.Add(city); db.CandidateProfiles.Add(profile);
        db.ShippedTitles.Add(new ShippedTitle { Id = Guid.NewGuid(), CandidateId = profile.Id, GameName = "Secret game", StudioName = "Secret studio", Role = "Artist", IsNda = true, HideStudioInPublic = true });
        db.PortfolioLinks.Add(new PortfolioLink { Id = Guid.NewGuid(), CandidateId = profile.Id, Title = "Bad", Url = "javascript:alert(1)" });
        await db.SaveChangesAsync();
        var storage = new Storage(); var service = new PublicPortfolioService(db, storage);
        Assert.False((await service.GetSettingsAsync(user.Id))!.Published);
        Assert.False(await service.SetPublishedAsync(user.Id, true));
        Assert.False(await service.SaveFieldsAsync(user.Id, PublicPortfolioFields.Games)); // name required
        Assert.True(await service.SaveFieldsAsync(user.Id, PublicPortfolioFields.Name | PublicPortfolioFields.Games | PublicPortfolioFields.Portfolio));
        var settings = (await service.GetSettingsAsync(user.Id))!;
        Assert.Null(await service.GetPublicAsync(settings.Slug!));
        Assert.Null(await service.OpenPublicPhotoAsync(settings.Slug!));
        Assert.True(await service.SetPublishedAsync(user.Id, true));
        var page = (await service.GetPublicAsync(settings.Slug!))!;
        Assert.Equal("Example Person", page.Name);
        Assert.Null(page.Headline); Assert.Null(page.Location); Assert.Null(page.About); Assert.False(page.HasPhoto);
        Assert.Equal("Confidential project", Assert.Single(page.Games).Name);
        Assert.Equal("Confidential studio", page.Games[0].Studio);
        Assert.Empty(page.Links);
        var json = JsonSerializer.Serialize(page);
        Assert.DoesNotContain("Secret game", json); Assert.DoesNotContain("Secret studio", json);
        Assert.DoesNotContain("12345678901", json); Assert.DoesNotContain("Private biography", json);
        Assert.Null(await service.OpenPublicPhotoAsync(settings.Slug!)); Assert.Equal(0, storage.Reads);
        Assert.True(await service.SaveFieldsAsync(user.Id, PublicPortfolioFields.Name | PublicPortfolioFields.Photo));
        await using (var photo = await service.OpenPublicPhotoAsync(settings.Slug!)) { Assert.NotNull(photo); }
        Assert.True(await service.SetPublishedAsync(user.Id, false));
        Assert.Null(await service.GetPublicAsync(settings.Slug!)); Assert.Null(await service.OpenPublicPhotoAsync(settings.Slug!));
        Assert.True(await service.SetPublishedAsync(user.Id, true));
        user.IsActive = false; await db.SaveChangesAsync();
        Assert.Null(await service.GetPublicAsync(settings.Slug!)); Assert.Null(await service.OpenPublicPhotoAsync(settings.Slug!));
    }
}
