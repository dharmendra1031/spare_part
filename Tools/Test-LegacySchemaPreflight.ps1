# Full migration-chain dependency audit on a disposable CI SQL Server only.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('LegacyCleanup_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'Contract.csproj')
@'
using Garage_spare_parts.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
var config = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("LEGACY_TEST_SQL") ?? throw new Exception("Missing disposable SQL connection."));
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || config.DataSource != "localhost,1433" || config.InitialCatalog != "master")
    throw new Exception("Only a disposable GitHub Actions SQL service is allowed.");
using var master = new SqlConnection(config.ConnectionString);
for (int i=0;;i++) { try { master.Open(); break; } catch(SqlException) when(i<45) { await Task.Delay(2000); } }
var name = "LegacyCleanupFixture_" + Guid.NewGuid().ToString("N");
using(var create = new SqlCommand($"CREATE DATABASE [{name}];",master)) await create.ExecuteNonQueryAsync();
try {
    config.InitialCatalog=name;
    config.Pooling=false;
    using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(config.ConnectionString, sql=>sql.CommandTimeout(180)).Options);
    await db.Database.MigrateAsync();
    var known=db.Database.GetMigrations().ToArray();
    var applied=(await db.Database.GetAppliedMigrationsAsync()).ToArray();
    if(!known.SequenceEqual(applied)) throw new Exception("Migration chain incomplete.");
    Console.WriteLine($"FULL MIGRATION CHAIN PASS ({applied.Length} migrations)");
    using var sqlConnection=new SqlConnection(config.ConnectionString);
    await sqlConnection.OpenAsync();
    using var audit=new SqlCommand(await File.ReadAllTextAsync(args[0]),sqlConnection);
    audit.CommandTimeout=180;
    using(var reader=await audit.ExecuteReaderAsync()){
        do {
            while(await reader.ReadAsync()){
                var row=new Dictionary<string,object?>();
                for(int i=0;i<reader.FieldCount;i++)row[reader.GetName(i)]=reader.IsDBNull(i)?null:reader.GetValue(i);
                Console.WriteLine(JsonSerializer.Serialize(row));
            }
        } while(await reader.NextResultAsync());
    }
    var definitions=new SortedDictionary<string,string>();
    using(var command=new SqlCommand("SELECT QUOTENAME(OBJECT_SCHEMA_NAME(object_id))+'.'+QUOTENAME(OBJECT_NAME(object_id)),definition FROM sys.sql_modules WHERE definition IS NOT NULL",sqlConnection))
    using(var reader=await command.ExecuteReaderAsync())while(await reader.ReadAsync())definitions[reader.GetString(0)]=reader.GetString(1);
    await File.WriteAllTextAsync(args[1],JsonSerializer.Serialize(definitions,new JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine("DEPENDENCY AUDIT PASS; no tables removed.");
} finally {
    using var drop=new SqlCommand($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];",master);
    await drop.ExecuteNonQueryAsync();
}
'@ | Set-Content (Join-Path $temp 'Program.cs')
try {
    & dotnet run --project (Join-Path $temp 'Contract.csproj') -c Release -- (Join-Path $root 'Database/34_LegacyCleanupPreflight.sql') (Join-Path $env:RUNNER_TEMP 'legacy-sql-definitions.json')
    if($LASTEXITCODE -ne 0){throw 'Full-schema migration/dependency audit failed.'}
} finally {Remove-Item -LiteralPath $temp -Recurse -Force}
