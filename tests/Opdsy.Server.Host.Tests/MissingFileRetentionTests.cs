using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class MissingFileRetentionTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clearing_missing_files_keeps_books_that_readers_have_state_for()
    {
        using var books = new TestDirectory("opdsy-retention-");
        Directory.CreateDirectory(books.Combine("library"));
        new EpubBuilder { Title = "Read" }.WriteTo(books.Combine("library", "read.epub"));
        new EpubBuilder { Title = "Unread" }.WriteTo(books.Combine("library", "unread.epub"));
        new EpubBuilder { Title = "Kept" }.WriteTo(books.Combine("library", "kept.epub"));
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        Assert.True(await WaitForAsync(factory, db => db.Publications.CountAsync(Token), 3));
        var libraryId = await QueryAsync(factory, async db =>
        {
            var read = await db.Publications.SingleAsync(p => p.Title == "Read", Token);
            var user = await db.Users.FirstAsync(Token);
            db.Favourites.Add(new Favourite { UserId = user.Id, PublicationId = read.Id, AddedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Token);
            return await db.Libraries.Select(l => l.Id).SingleAsync(Token);
        });

        File.Delete(books.Combine("library", "read.epub"));
        File.Delete(books.Combine("library", "unread.epub"));
        using (var scan = await admin.PostAsync(new Uri($"/api/admin/libraries/{Id(libraryId)}/scan", UriKind.Relative), null, Token))
        {
            Assert.Equal(HttpStatusCode.Accepted, scan.StatusCode);
        }

        Assert.True(await WaitForAsync(factory, db => db.LibraryFiles.CountAsync(f => f.IsMissing, Token), 2));
        using var cleared = await admin.DeleteAsync(new Uri($"/api/admin/files/missing?libraryId={Id(libraryId)}", UriKind.Relative), Token);
        var titles = await QueryAsync(factory, db => db.Publications.OrderBy(p => p.Title).Select(p => p.Title).ToListAsync(Token));

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(["Kept", "Read"], titles);
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static async Task<T> QueryAsync<T>(OpdsyServerFactory factory, Func<OpdsyDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<OpdsyDbContext>());
    }

    private static async Task<bool> WaitForAsync(OpdsyServerFactory factory, Func<OpdsyDbContext, Task<int>> count, int expected)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            if (await QueryAsync(factory, count) == expected)
            {
                return true;
            }

            await Task.Delay(100, Token);
        }

        return false;
    }
}
