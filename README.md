# MyApp – Online Shopping Platform (Backend)

REST API for an online store, built with **ASP.NET Core (.NET 10)**, **EF Core**, **SQL Server** and **JWT** authentication (ASP.NET Core Identity).

## Features
- **Catalog**: products with categories (and subcategories), tags, images and stock levels
- **Search**: filter by text, category, tag, price range, rating and stock; sorting and paging
- **Cart**: add, change quantity and remove items, with a price summary
- **Orders**: checkout from the cart; status tracking Pending → Processing → Shipped → Delivered (or Cancelled)
- **Account**: register/login, saved addresses (with a default), order history
- **Reviews**: 1–5 star ratings per product, only after a delivered order
- **Coupons**: percentage or fixed discounts applied at checkout
- **Admin panel**: manage products, categories, tags, orders, coupons, reviews and users (block, roles), plus a dashboard
- **Vendor area**: vendors manage their own products and see orders for them

Roles: **Admin**, **Vendor**, **Customer** (new users are Customers).

## Project structure
| Project | Layer |
|---|---|
| `MyApp.Api` | Controllers, auth setup, Swagger (entry point) |
| `MyApp.BLL` | Business logic: services, DTOs, validation |
| `MyApp.DAL` | `AppDbContext`, entity configurations, migrations, seeding |
| `MyApp.Core` | Entities, enums, role names |

Dependencies go one way: Api → BLL → DAL → Core.

## Getting started
**Requirements:** .NET 10 SDK, SQL Server (Express is fine), and the EF tools (`dotnet tool install --global dotnet-ef`).

1. **Create the settings file.** Copy `MyApp.Api/appsettings.Development.example.json` to `MyApp.Api/appsettings.Development.json`, then fill in:
   - `ConnectionStrings:DefaultConnection`: your SQL Server (default is `localhost\SQLEXPRESS`, Windows login)
   - `Jwt:SecretKey`: a random string, at least 32 characters
   - `SeedAdmin:Password`: password for the admin account created at startup

   This file is git-ignored. You can also keep the secrets in user secrets instead (`dotnet user-secrets set "Jwt:SecretKey" "..."` in `MyApp.Api`).

2. **Create the database and tables** (from the solution folder):
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT = 'Development'
   dotnet ef database update --project MyApp.DAL --startup-project MyApp.Api
   ```

3. **Run the API:**
   ```powershell
   cd MyApp.Api
   dotnet run --launch-profile http
   ```
   On first start it creates the roles and the admin account (`admin@myapp.local`).

4. **Try it** in Swagger UI at http://localhost:5127/swagger. Log in with `POST /api/auth/login`, click **Authorize**, and paste the `accessToken`.

## Notes
- Errors are returned as ProblemDetails JSON (`title`, `status`, `detail`).
- Payment is cash on delivery: an order becomes **Paid** when it is Delivered.
- Uploaded product images are stored in `MyApp.Api/wwwroot/uploads/products`.
