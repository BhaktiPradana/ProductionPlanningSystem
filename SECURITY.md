# Security Policy

## Security Practices

This application is built with security-first engineering practices:

- **Secrets Management:** Never commit database credentials, SMTP/FTP passwords, or API keys to source control. Use `.NET User Secrets` (`dotnet user-secrets`) in development and environment variables or a secret vault in production.
- **SQL Injection Protection:** All database access uses parameterized queries via Entity Framework Core and/or Dapper.
- **Authentication & Password Storage:** Passwords are securely hashed (BCrypt / ASP.NET Core Identity / HMAC-SHA512) and never stored in plaintext.
- **Transport Security:** Enforce HTTPS/TLS and encrypted SQL Server connections in production environments.

## Reporting a Vulnerability

If you discover a security vulnerability, please do not open a public issue. Contact the maintainer directly with reproduction steps so the issue can be assessed and patched promptly.
