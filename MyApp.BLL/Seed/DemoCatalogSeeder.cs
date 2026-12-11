using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyApp.BLL.Common;
using MyApp.BLL.Services;
using MyApp.Core.Constants;
using MyApp.Core.Entities;
using MyApp.DAL.Data;

namespace MyApp.BLL.Seed;

/// <summary>
/// Fills the shop with a sample catalog from SeedData/demo-catalog.json: categories (with subcategories), tags,
/// a vendor account and products with pictures from SeedData/products/{product-slug}.png.
/// Only adds what is missing (categories and tags by slug, products by name), so it is safe to run on every start
/// and never changes or removes existing data. Switched on with DemoData:Enabled.
/// </summary>
public static class DemoCatalogSeeder
{
    private const string CatalogFile = "demo-catalog.json";
    private const string ImageFolder = "products";

    public static async Task SeedAsync(IServiceProvider services, string seedDataPath,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DemoCatalogSeeder));

        var catalogPath = Path.Combine(seedDataPath, CatalogFile);
        if (!File.Exists(catalogPath))
        {
            logger.LogWarning("Demo catalog not found at {Path}; skipping", catalogPath);
            return;
        }

        var catalog = JsonSerializer.Deserialize<DemoCatalog>(await File.ReadAllTextAsync(catalogPath, cancellationToken),
                          new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                      ?? throw new InvalidOperationException($"{catalogPath} is empty.");

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

        var vendor = await EnsureVendorAsync(userManager, catalog.Vendor);
        var categoryIds = await EnsureCategoriesAsync(db, catalog.Categories, cancellationToken);
        var tagIds = await EnsureTagsAsync(db, catalog.Tags, cancellationToken);

        // Products are matched by name, deleted ones included, so a product an admin deleted isn't brought back.
        var existingNames = (await db.Products.Select(p => p.Name).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = 0;
        foreach (var item in catalog.Products.Where(p => !existingNames.Contains(p.Name)))
        {
            if (!categoryIds.TryGetValue(SlugHelper.Generate(item.Category), out var categoryId))
            {
                logger.LogWarning("Demo product {Name}: unknown category {Category}; skipped", item.Name, item.Category);
                continue;
            }

            var product = new Product
            {
                Name = item.Name,
                Description = item.Description,
                Price = item.Price,
                StockQuantity = item.Stock,
                IsActive = true,
                CategoryId = categoryId,
                VendorId = vendor.Id,
                ProductTags = item.Tags
                    .Select(name => tagIds.GetValueOrDefault(SlugHelper.Generate(name)))
                    .Where(id => id != 0)
                    .Distinct()
                    .Select(id => new ProductTag { TagId = id })
                    .ToList()
            };

            var imagePath = Path.Combine(seedDataPath, ImageFolder, SlugHelper.Generate(item.Name) + ".png");
            if (File.Exists(imagePath))
            {
                await using var image = File.OpenRead(imagePath);
                var url = await fileStorage.SaveAsync(image, ".png", ImageFolder, cancellationToken);
                product.Images.Add(new ProductImage { Url = url, IsMain = true, SortOrder = 0 });
            }

            db.Products.Add(product);
            added++;
        }

        await db.SaveChangesAsync(cancellationToken);

        if (added > 0)
            logger.LogInformation("Demo catalog: added {Count} products", added);
    }

    private static async Task<AppUser> EnsureVendorAsync(UserManager<AppUser> userManager, DemoVendor info)
    {
        var vendor = await userManager.FindByEmailAsync(info.Email);
        if (vendor is null)
        {
            vendor = new AppUser
            {
                UserName = info.Email,
                Email = info.Email,
                FullName = info.FullName,
                EmailConfirmed = true
            };
            // A random password: the account only owns the sample products. An admin can reset it if needed.
            var result = await userManager.CreateAsync(vendor, $"Vd{Guid.NewGuid():N}!");
            if (!result.Succeeded)
                throw new InvalidOperationException(
                    "Failed to create the demo vendor: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        if (!await userManager.IsInRoleAsync(vendor, Roles.Vendor))
            await userManager.AddToRoleAsync(vendor, Roles.Vendor);

        return vendor;
    }

    // Returns slug -> id for every category in the file (existing or new).
    private static async Task<Dictionary<string, int>> EnsureCategoriesAsync(AppDbContext db,
        IReadOnlyList<DemoCategory> tree, CancellationToken cancellationToken)
    {
        var bySlug = await db.Categories.ToDictionaryAsync(c => c.Slug, cancellationToken);
        var ids = new Dictionary<string, int>();

        async Task AddLevelAsync(IReadOnlyList<DemoCategory> level, int? parentId)
        {
            foreach (var item in level)
            {
                var slug = SlugHelper.Generate(item.Name);
                if (!bySlug.TryGetValue(slug, out var category))
                {
                    category = new Category
                    {
                        Name = item.Name,
                        Slug = slug,
                        Description = item.Description,
                        ParentCategoryId = parentId
                    };
                    db.Categories.Add(category);
                    await db.SaveChangesAsync(cancellationToken); // children need the id
                    bySlug[slug] = category;
                }

                ids[slug] = category.Id;
                await AddLevelAsync(item.Children ?? [], category.Id);
            }
        }

        await AddLevelAsync(tree, null);
        return ids;
    }

    // Returns slug -> id for every tag in the file (existing or new).
    private static async Task<Dictionary<string, int>> EnsureTagsAsync(AppDbContext db, IReadOnlyList<string> names,
        CancellationToken cancellationToken)
    {
        var bySlug = await db.Tags.ToDictionaryAsync(t => t.Slug, cancellationToken);
        foreach (var name in names)
        {
            var slug = SlugHelper.Generate(name);
            if (bySlug.ContainsKey(slug))
                continue;
            var tag = new Tag { Name = name, Slug = slug };
            db.Tags.Add(tag);
            bySlug[slug] = tag;
        }

        await db.SaveChangesAsync(cancellationToken);
        return bySlug.ToDictionary(t => t.Key, t => t.Value.Id);
    }

    private record DemoCatalog(
        DemoVendor Vendor,
        IReadOnlyList<DemoCategory> Categories,
        IReadOnlyList<string> Tags,
        IReadOnlyList<DemoProduct> Products);

    private record DemoVendor(string Email, string FullName);

    private record DemoCategory(string Name, string? Description, IReadOnlyList<DemoCategory>? Children);

    private record DemoProduct(
        string Name,
        string Category,
        decimal Price,
        int Stock,
        IReadOnlyList<string> Tags,
        string Description);
}
