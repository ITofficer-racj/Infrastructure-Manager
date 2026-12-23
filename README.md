# Infrastructure Manager

A self-hosted inventory and maintenance application for IT teams. Document infrastructure, track renewals and keep operating procedures with the devices they describe.

**Version 2.4 · ASP.NET Core MVC · MySQL · Windows Server / IIS · MIT**

## Features

| Area | What you can do |
| --- | --- |
| Dashboard | Review expiring contracts, warranty dates, maintenance progress and inventory counts. |
| Inventory | Track physical and virtual servers, employee computers, printers, storage, UPS units, racks and applications. |
| Networking | Document firewalls, routers, switches, ports, VLANs, Wi-Fi, VPN and internet services. |
| IP management | Add IPv4 networks, DHCP ranges and reservations. Review duplicate and unrecorded addresses. |
| CCTV and phones | Reuse camera records across recorders, document viewing permissions and maintain phone inventories. |
| Maintenance | Plan annual checks and record individual repairs, costs and assignments. |
| Documentation | Store procedures, linked devices, revision notes and attachments in an admin-only section. |
| Operations | Search records, review data quality, export reports and manage local accounts, audit history, deleted records and backups. |

The inventory starts empty. IP availability is based on recorded information. Verify addresses before assigning them. Dates use UTC. Use a consistent currency for cost entries.

## Fresh installation

Use a dedicated Windows host on a private network. Install IIS and the ASP.NET Core 10 Hosting Bundle, and set up a local MySQL 8 server with TLS on port 3306. Build on a machine with the .NET 10 SDK. Run commands from the repository root.

### 1. Build

```powershell
dotnet restore .\src\Manager.csproj
dotnet publish .\src\Manager.csproj -c Release --no-restore -o .\site
```

Keep the generated site folder beside the scripts in a private staging directory accessible only to administrators. Keep the source tree, scripts, SQL, keys and backups outside the IIS web root.

### 2. Prepare the database

Run [schema.sql](schema.sql) once as a database administrator on a fresh instance. It creates the infra_manager database and seven empty tables. Create a local application account with a unique generated password. MySQL 8.0.18 or later supports the following syntax.

```sql
CREATE USER 'infra_app'@'localhost' IDENTIFIED BY RANDOM PASSWORD;
GRANT SELECT, INSERT, UPDATE, DELETE ON `infra\_manager`.* TO 'infra_app'@'localhost';
```

Store the generated password privately. Check the effective grants and ensure the account works from the local application host. The application uses a loopback connection and requires TLS.

### 3. Configure IIS

1. Create a dedicated 64-bit integrated pool named **InfraManager** with No Managed Code and ApplicationPoolIdentity.
2. Create a stopped IIS site named **InfraManager** using that pool. Point it at a new deployment directory containing only the contents of the published site folder. Grant the pool identity read and execute access.
3. Bind HTTPS with a trusted certificate matching your hostname. Restrict access to authorized clients using your network and IIS controls.
4. Run the following in elevated Windows PowerShell from the staging directory.

```powershell
.\Initialize.ps1
```

Enter the database password and create the first local Admin account. There is no default login. Use 3–64 letters, digits, dots, underscores or hyphens for the login and 14–128 characters for the password. The setup creates protected configuration under %ProgramData%\InfraManager. If interrupted, inspect permissions and setup state before retrying. With the correct directories and permissions already established, resume using `dotnet .\site\Manager.dll --init`.

Start the site and open the HTTPS address. Sign in and verify Dashboard, Renewals and IP Manager. Add networks appropriate to your environment. Create a separate Report account for limited access. Review [SECURITY.md](SECURITY.md) before using real data.

### 4. Set up backups

After the first sign-in creates the application keys, run the following from the same elevated staging directory.

```powershell
.\Install-Backup.ps1
```

Store the recovery password separately. The installer creates a protected worker, verifies the initial archive and registers a scheduled task. Check **Backup & Restore** and maintain independent off-host copies. Read [the recovery guide](RECOVERY.md) and test a restore on an isolated host.

## Importing records

See [IMPORTS.md](IMPORTS.md) for spreadsheet layouts. Never commit populated workbooks, exported records, local configuration or log files.

## Scope and license

This source distribution is intended for a new installation. It does not migrate data from customized deployments. Keep application and backup worker versions together. Review the [MIT license](LICENSE). Dependencies retain their own licenses.
