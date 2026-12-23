# Security and reporting

This application handles privileged infrastructure information. Use it behind private access controls. A successful build is not a security audit.

- Restrict the site to approved users and devices. Use HTTPS and an access gateway with MFA for remote users.
- Create individual accounts. Verify what Report users can see before granting access. Keep credentials out of names, notes, documents and exported reports.
- Protect database storage, application keys, backup archives and recovery passwords separately. Ordinary inventory fields may be readable in the database.
- Treat uploaded files as untrusted. Format checks do not replace malware scanning. Scan files before uploading and before opening them.
- Restrict write access to the deployment and scheduled worker directories. Review updates to the runtime, database and packages.
- Test restoration with synthetic data before relying on backups. Use a separate host for recovery exercises.

Report security issues privately to the maintainer using GitHub private vulnerability reporting when enabled. Do not post credentials, identifiers, internal network data or sensitive reproduction material in public issues.
