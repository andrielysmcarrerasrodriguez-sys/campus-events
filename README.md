
# Campus Events Management System (CEMS)

Course Project #1 — server-rendered ASP.NET Core MVC application.

## Prerequisites

- .NET 10.x SDK
- SQL Server or SQL Server Express
- A valid SQL Server connection string named `DefaultConnection` in the application's configuration

## Run from the project folder

Open the `CampusEvents` folder (the folder containing `CampusEvents.csproj`) in Visual Studio Code.

Open **Terminal > New Terminal**, then run:

```cmd
dotnet restore
dotnet build
dotnet run --launch-profile http
```

Open the URL printed in the terminal (the current HTTP profile uses `http://localhost:5275`) and select **Events**.

## Optional: run with HTTPS

If you want to trust the local ASP.NET Core development certificate, run this once:

```cmd
dotnet dev-certs https --trust
```

Then start the HTTPS profile:

```cmd
dotnet run --launch-profile https
```

The current HTTPS profile uses `https://localhost:7106`. Always use the address printed by the application if it differs.

## Database

The application uses Entity Framework Core with SQL Server. Its connection string is named `DefaultConnection`. Database migrations are in the `Migrations` folder.

If the database needs to be created or updated, and the Entity Framework CLI tool is installed, run from the same project folder:

```cmd
dotnet ef database update
```

Do not include database passwords or other secrets in Git commits.

## Current project structure

- `Controllers/` — MVC request handlers
- `Models/` — application data models
- `Views/` — Razor pages
- `Data/` — database context and initialization
- `Services/` — application services
- `Migrations/` — database schema migrations
- `wwwroot/` — CSS and other static assets

## Testing status

Automated tests have not yet been added to this project. Automated verification is required by the current approved SRS baseline and remains to be implemented and verified.

Once a test project has been created and added to the solution, run its tests with the appropriate `dotnet test` command.
