# Production Planning & Live Monitoring System

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square&logo=dotnet)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-MVC-512BD4?style=flat-square)
![SQL Server](https://img.shields.io/badge/SQL%20Server-Dapper-CC2927?style=flat-square&logo=microsoftsqlserver)

A real-time **Manufacturing Production Planning, Kitting Shortage, and ICT/FCT Monitoring Platform** built with ASP.NET Core 9 and Dapper. Integrates production schedules, supermarket inventory availability, and hourly test-station output into a unified operational command center.

## Key Features

- **Production Plan & Schedule Management:** Upload and track master production schedules via Excel (`ClosedXML`) with historical versioning.
- **Real-Time Kitting Shortage Alerts:** Cross-references production requirements against live inventory (`InventoryService`) to flag component shortages proactively.
- **ICT/FCT Hourly Monitoring:** Dedicated `IctFctController` tracking hourly testing throughput vs. target output (`IctFctHourlyViewModel`).
- **Live Shop-Floor Dashboard:** Real-time operational visibility across lines, targets, and schedule adherence.
- **Multi-Database Architecture:** High-performance read/write queries across Planner, Inventory, and ICT/FCT databases using `Dapper` and `Microsoft.Data.SqlClient`.
- **Secure Access Control:** BCrypt password hashing (`BCrypt.Net-Next`) with structured `Serilog` audit logging.

## Tech Stack

| Layer | Technology |
| :--- | :--- |
| **Backend** | ASP.NET Core 9.0 MVC (C#) |
| **Data Access** | Dapper, Microsoft.Data.SqlClient |
| **Excel & Storage** | ClosedXML, FTP Service |
| **Security & Logging** | BCrypt.Net-Next, Serilog (Console & File) |
| **Frontend** | Razor Views, Bootstrap, JavaScript |

## Getting Started

### Prerequisites
- [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- SQL Server with Planner, Inventory, and ICT/FCT databases

### Configuration
Configure the three database connection strings and FTP settings via `dotnet user-secrets` or `appsettings.json`:

```bash
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SERVER;Database=Planner_DB;User ID=YOUR_USER;Password=YOUR_PASS;Encrypt=True;TrustServerCertificate=True;"
```

### Run Locally

```bash
dotnet restore
dotnet run
```

## Author

**Bhakti Pradana** — Full-Stack Software Engineer
