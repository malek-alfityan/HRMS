# Deployment on Windows

How to run HRMS for real users on a Windows computer: Windows Server 2022 or newer, or Windows 11 Pro for a trial.
The scripts in `deploy` do the work. GitHub tests them on a new Windows machine after every change
(`.github/workflows/deployment.yml`).

| Where | What |
| --- | --- |
| IIS, site and application pool `HRMS` | Runs the site, also after a restart of Windows |
| SQL Server Express, database `HrmsProd` | The data |
| `C:\HRMS\site` | The program and `appsettings.Production.json` |
| `C:\HRMS\photos` | The employee photos |
| `C:\HRMS\backups` | One folder for every day |

## 1. Build the release (on a developer machine)

```
powershell deploy\Build-Release.ps1
```

This makes the folder `release` with the site and the scripts. Copy it to the server. The server does not need the code or the SDK.

## 2. Prepare the server (once)

1. Install [SQL Server Express](https://www.microsoft.com/sql-server/sql-server-downloads) with the "Basic" choice.
2. Open PowerShell as administrator in the folder `release` and run one of these lines:

   ```
   # A server. The certificate of the name is already in "Personal" of the computer (certlm.msc).
   .\Install-Server.ps1 -HostName hrms.company.com -CertificateThumbprint <thumbprint>

   # A trial. It makes its own certificate, and the site opens on this computer only.
   .\Install-Server.ps1 -HostName hrms.local
   ```

3. The first time it turns on IIS, then stops and asks for the
   [.NET 10 Hosting Bundle](https://dotnet.microsoft.com/download/dotnet/10.0). Install it and run the same line again.

If Windows refuses to run the scripts, first run `Set-ExecutionPolicy -Scope Process RemoteSigned`. For files that were
downloaded, also run `Get-ChildItem -Recurse | Unblock-File`.

## 3. Put the site on it (the first time and for every new version)

```
.\Update-Site.ps1
```

It makes a backup, stops the site, updates the database, copies the files and starts the site again.
When the database update fails, the old version starts again.

## 4. The first accounts (once)

```
cd C:\HRMS\site
.\HRMS.Web.exe --setup
```

It asks for the Admin and the first HR Manager. Both choose a new password at the first sign-in. The HR Manager then adds
the departments, the public holidays and the employees, and the Admin checks the work hours and adds the accounts.

## 5. Optional

- Suggested holidays: `.\Set-HolidayApiKey.ps1` asks for the key of Calendarific.
- SQL Server uses the memory that it finds, up to about 1.4 GB in Express. On a small computer limit it, for example:
  `EXEC sp_configure 'show advanced options', 1; RECONFIGURE; EXEC sp_configure 'max server memory (MB)', 1024; RECONFIGURE;`

## Backup

Every day at 2:00, or when the computer starts if it was off, Windows runs `Backup-Site.ps1` (Task Scheduler, `HRMS backup`).
A backup is one folder with the database, the photos and the settings. Backups older than 14 days are deleted.

- **Copy the folder `C:\HRMS\backups` to another disk or computer too.** A broken disk takes the backups with it.
  They hold personal data, so protect the copy like the server.
- Test a backup, for example every month. The site keeps running:

  ```
  C:\HRMS\scripts\Restore-Site.ps1
  ```

- Go back to a backup. What was entered after it is lost, so the script asks first and makes a backup of today:

  ```
  C:\HRMS\scripts\Restore-Site.ps1 -Backup C:\HRMS\backups\2026-12-28_020000 -Replace
  ```

- A new server after a disaster: do steps 2 and 3, copy the backup folder to `C:\HRMS\backups`, and restore it with `-Replace`.
  The API key of the holidays is not in the backup.

## Settings

`C:\HRMS\site\appsettings.Production.json` holds what differs from `appsettings.json`: the name of the site, the database and
the photo folder (example: `deploy/appsettings.Production.example.json`). An update does not touch it. It has no passwords:
the site signs in to SQL Server with its own Windows account. After a change, restart the pool: `Restart-WebAppPool HRMS`.

## When something is wrong

| Problem | Where to look |
| --- | --- |
| The site does not open, or shows an error with a reference number | Event Viewer, Windows Logs > Application, sources `HRMS` and `IIS AspNetCore Module V2` |
| "Bad Request - Invalid Hostname" or 404 from IIS | The address must be the name in `AllowedHosts` and in the bindings of IIS |
| The browser warns about the certificate | It is expired, or it is the trial certificate opened on another computer |
| Yesterday's backup is missing | Event Viewer, source `HRMS`: "The backup failed" and the reason |

## Remove a trial

As administrator. This deletes the data too:

```
Import-Module WebAdministration
Remove-Website HRMS; Remove-WebAppPool HRMS
Unregister-ScheduledTask 'HRMS backup' -Confirm:$false
Remove-Item C:\HRMS -Recurse
Get-ChildItem Cert:\LocalMachine\My, Cert:\LocalMachine\Root | Where-Object Subject -eq 'CN=hrms.local' | Remove-Item
```

Then remove the line `127.0.0.1 hrms.local` from `C:\Windows\System32\drivers\etc\hosts`, and delete the database with
`DROP DATABASE HrmsProd`.
