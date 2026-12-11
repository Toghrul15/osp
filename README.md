# MyApp – Online Shopping Platform (Backend)

REST API for an online store, built with **ASP.NET Core (.NET 10)**, **EF Core**, **SQL Server** and **JWT** authentication (ASP.NET Core Identity).

## Features
- **Catalog**: products with categories (and subcategories), tags, images and stock levels
- **Search**: filter by text, category, tag, price range, rating and stock; sorting and paging
- **Cart**: add, change quantity and remove items, with a price summary
- **Orders**: checkout from the cart; status tracking Pending → Processing → Shipped → Delivered (or Cancelled)
- **Payments**: cash on delivery, or card through **Stripe Checkout** (with automatic refunds on cancellation)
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
   With the `http`/`https` launch profiles it also adds a **sample catalog** (5 categories with subcategories,
   6 tags and 30 products with pictures, owned by `vendor@myapp.local`) from `MyApp.Api/SeedData`.
   It only adds what is missing, so it is safe on every start; turn it off with `DemoData:Enabled = false`
   (it is off by default outside those profiles). After editing `SeedData/demo-catalog.json`, regenerate the
   pictures with `SeedData/make-product-images.ps1`.

4. **Try it** in Swagger UI at http://localhost:5127/swagger. Log in with `POST /api/auth/login`, click **Authorize**, and paste the `accessToken`.

## Card payments (Stripe)
Card payments are optional: without Stripe keys the API runs normally and only card checkout is refused (503).

1. Create a free Stripe account and stay in **test mode**. Copy the secret key (`sk_test_...`) from
   Developers → API keys, then in `MyApp.Api`:
   ```powershell
   dotnet user-secrets set "Stripe:SecretKey" "sk_test_..."
   ```
2. Forward Stripe's webhooks to the local API with the [Stripe CLI](https://docs.stripe.com/stripe-cli):
   ```powershell
   stripe login
   stripe listen --forward-to http://localhost:5127/api/payments/stripe/webhook
   ```
   It prints a signing secret (`whsec_...`): `dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..."`, then restart the API.
   Keep `stripe listen` running while testing.
3. Pay with the test card `4242 4242 4242 4242`, any future date and any CVC.

`Stripe:FrontendBaseUrl` (in `appsettings.json`) is where Stripe sends the customer back (`order.html` of the frontend).
For real payments use live keys and add the webhook endpoint (`https://<your-api>/api/payments/stripe/webhook`,
events `checkout.session.*`) in the Stripe dashboard instead of `stripe listen`.

## Notes
- Errors are returned as ProblemDetails JSON (`title`, `status`, `detail`).
- Cash on delivery: an order becomes **Paid** when it is Delivered. Card: **Paid** as soon as Stripe confirms the payment;
  an unpaid card order is cancelled automatically when its payment page expires (30 minutes).
- Uploaded product images are stored in `MyApp.Api/wwwroot/uploads/products`.
