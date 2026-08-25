<#
Script: update-database.ps1
Purpose: Install or restore dotnet-ef tool, create an initial migration (if none exists), and apply migrations to update the database.

Usage:
  .\scripts\update-database.ps1

Notes:
 - This script expects the current working directory to be the repository root (where the .csproj lives).
 - Adjust the migration name or project/startup-project arguments if your solution layout differs.
#>

Set-StrictMode -Version Latest

Write-Host "== EF Core database update script =="

# Ensure .NET SDK is available
try {
	dotnet --version | Out-Null
} catch {
	Write-Error "dotnet SDK is not available on PATH. Install .NET SDK to continue.";
	exit 1
}

# Ensure a local tool manifest exists and dotnet-ef is installed/restored
if (-not (Test-Path -Path ".config\dotnet-tools.json")) {
	Write-Host "Creating dotnet tool manifest and installing dotnet-ef (local)."
	dotnet new tool-manifest --force
	dotnet tool install dotnet-ef --version 8.0.11
} else {
	Write-Host "Restoring dotnet tools..."
	dotnet tool restore
}

# Parameters
$project = "ProSolutionAPI2.csproj"
$migrationName = "InitialCreate"
$migrationsDir = "Migrations"

if (-not (Test-Path -Path $project)) {
	Write-Error "Project file $project not found in the current directory. Run this script from repository root where the .csproj is located."
	exit 1
}

# Create initial migration if migrations folder doesn't exist
if (-not (Test-Path -Path $migrationsDir)) {
	Write-Host "No Migrations folder found. Creating initial migration '$migrationName'."
	dotnet ef migrations add $migrationName --project $project --output-dir $migrationsDir
} else {
	Write-Host "Migrations folder exists. Skipping creation of initial migration."
}

Write-Host "Applying migrations to the database..."
dotnet ef database update --project $project

Write-Host "Database update complete."
