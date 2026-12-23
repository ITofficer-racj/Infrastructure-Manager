# Backup and recovery

Keep the matching application release, verified backup archives and recovery password separately. Practice recovery on an isolated host.

## Web restore (Admin, same installation)
Open /backups, expand an archive and enter the current admin password plus that archive's recovery password. Verify authenticates the archive without changing inventory. Restore opens confirmation. Cancel by leaving the page. A one-use ticket expires after three minutes. Five failed checks per admin in fifteen minutes pause checks. Keep other users out during maintenance. Do not test Restore on live data.

Type RESTORE and press Restore and sign out only if replacing the active data is intended. The server verifies the selected bytes again and writes an encrypted, verified copy under C:\InfraManager-Backups\BeforeRestore using the entered recovery password. It restores all inventory, attachments, users and reminders in a MySQL transaction. The current activity history is preserved. The selected archive must match the local key ring and table columns. At least one enabled, unlocked administrator must exist in the backup. Restoring rolls back passwords, roles and account status too. Sign in again with a restored administrator account. Review access and verify critical records. If the browser connection drops, check the activity log before retrying. Before copies can be selected in the same list. They are never auto-deleted. Include the subfolder in off-site backups.

## Emergency PowerShell (website unavailable)
Retain Restore.ps1 with the full release. Run in elevated Windows PowerShell. With no switch it prompts for a local archive and verifies it only.

    .\Restore.ps1

For actual offline recovery follow the clean-host instructions below through step 3, using the following command instead of the direct dotnet restore invocation. The tool requires the dedicated website and pool stopped and the task absent or disabled. Never clear live tables. Supply the target database login password when prompted on a new host, then the archive password, then RESTORE. The script does not start services.

    .\Restore.ps1 -Restore -Archive 'C:\SecureTransfer\selected.imgr'

## Offline restore to a clean, isolated Windows host
1. Use a clean Windows host with .NET 10 Hosting Bundle, MySQL 8.0 with TLS, the dedicated IIS pool InfraManager and a stopped site. Keep it isolated from users. Do not run --init. Never clear a live database. For a rollback, recover to an isolated target and validate before cutover.
2. Create the empty infra_manager database with utf8mb4 and the local infra_app with SELECT, INSERT, UPDATE and DELETE on it. As database administrator run the packaged schema.sql once. Leave all seven tables empty.
3. Extract this release in an administrator-only directory. From it run elevated Windows PowerShell.

        .\Install-Backup.ps1 -RecoveryOnly
        dotnet C:\InfraManager-Backups\worker\Manager.dll --imgr-restore "C:\SecureTransfer\selected.imgr"

4. Supply the target database password, then the archive recovery password. Confirm by typing RESTORE. Restore rejects nonempty tables and mismatched columns, imports data in one transaction, randomizes user session stamps and records a recovery event. Configuration and keys are separate filesystem writes and may remain on a failed restore. If that occurs, keep IIS stopped and restart with a clean isolated target. Do not reuse a partially recovered installation.
5. Deploy site contents. Start the pool and site on the isolated host. Test an existing admin login, password reveal, attachments, channel links, archived records and reports. Keep the original system intact until successful verification. Run Install-Backup.ps1 normally on the recovered host to set a new recovery password and schedule future backups. Keep the old password for old archives.
