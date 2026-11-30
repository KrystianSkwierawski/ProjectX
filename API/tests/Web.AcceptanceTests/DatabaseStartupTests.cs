using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;
using ProjectX.Infrastructure.Identity;
using ProjectX.Infrastructure.Persistance;

namespace ProjectX.Web.AcceptanceTests;

public class DatabaseStartupTests
{
    private const InventoryItemEnum RetiredItem = (InventoryItemEnum)30_000;

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Production", true)]
    [InlineData("Development", true)]
    public async Task Startup_SynchronisesRetainedDatabaseUnlessSkipped(string environment, bool skipInitialization)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .Options;

        await using var factory = new StartupFactory(options, environment, skipInitialization);
        await using (var existingDatabase = new ApplicationDbContext(options))
        {
            var user = new ApplicationUser { UserName = "existing-player" };
            existingDatabase.ApplicationUsers.Add(user);
            existingDatabase.Characters.Add(new Character
            {
                Name = "Existing character",
                ApplicationUserId = user.Id,
                CharacterInventory = new CharacterInventory { Count = 12, Inventory = new([new(InventoryItemEnum.Wood, 3)]) }
            });
            existingDatabase.InventoryItems.AddRange(
                new InventoryItem { Id = InventoryItemEnum.Wood, Name = "Old wood", MaxCount = 1 },
                new InventoryItem { Id = RetiredItem, Name = "Retired item", MaxCount = 1 });

            await existingDatabase.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        await using var database = new ApplicationDbContext(options);

        var player = await database.ApplicationUsers.SingleAsync();
        var character = await database.Characters
            .Include(x => x.CharacterInventory)
            .SingleAsync();

        var wood = await database.InventoryItems.FindAsync(InventoryItemEnum.Wood);
        var retired = await database.InventoryItems.FindAsync(RetiredItem);
        var missing = await database.InventoryItems.FindAsync(InventoryItemEnum.CopperOre);

        Assert.Equal("existing-player", player.UserName);
        Assert.Equal("Existing character", character.Name);
        Assert.Equal(3, character.CharacterInventory.Inventory.GetCount(InventoryItemEnum.Wood));
        Assert.Empty(await database.Roles.ToArrayAsync());

        if (skipInitialization)
        {
            Assert.Equal("Old wood", wood!.Name);
            Assert.NotNull(retired);
            Assert.Null(missing);
        }
        else
        {
            Assert.Equal(nameof(InventoryItemEnum.Wood), wood!.Name);
            Assert.Equal(byte.MaxValue, wood.MaxCount);
            Assert.Null(retired);
            Assert.NotNull(missing);
        }
    }

    private sealed class StartupFactory(DbContextOptions<ApplicationDbContext> options, string environment, bool skipInitialization)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("JwtSettings:SecurityKey", "projectx-db-startup-tests-signing-key-long-enough-for-test-host");
            builder.UseSetting("JwtSettings:ValidIssuer", nameof(DatabaseStartupTests));
            builder.UseSetting("JwtSettings:ValidAudience", nameof(DatabaseStartupTests));
            builder.UseSetting("SkipDatabaseInitialization", skipInitialization.ToString());
            builder.UseSetting("UseInMemoryDatabase", bool.TrueString);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.AddSingleton(options);
            });
        }
    }
}
