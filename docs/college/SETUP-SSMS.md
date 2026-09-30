# Setting up the database in SSMS

This guide takes you from a fresh Windows PC to AI Wealth Simulator running on its own SQL Server database. Follow the
parts in order. For what the tables and procedures are, see [../DATABASE.md](../DATABASE.md).

| Part | What you do |
|---|---|
| A | Install SQL Server Express |
| B | Install SSMS |
| C | Connect SSMS to `.\SQLEXPRESS` |
| D | Run scripts 01 to 05 (or do part E instead) |
| E | Restore the backup instead of running the scripts |
| F | Run the app and check it uses SQL Server |
| G | Troubleshooting |

## What you need

- A Windows 10 or 11 PC, and an internet connection for the downloads.
- The project folder (the one that contains `AIWealthSimulator.csproj` and the `SQL Scripts` folder).

## Part A: Install SQL Server Express

SQL Server Express is the free edition of SQL Server. The scripts work on SQL Server 2019 or later. The backup file in
part E was made on **SQL Server 2025**, and it will only restore on 2025 or newer, so install the latest Express if
you can.

1. In your browser, go to Microsoft's **SQL Server downloads** page and download **Express**.
2. Run the downloaded file.
3. Choose the installation type **Basic**.
4. Accept the licence terms.
5. Leave the install location as it is and click **Install**. Wait until it finishes.
6. The last screen shows the **instance name**. It should be **`SQLEXPRESS`**. Write it down if it is different
   (see "The instance name is different" in part G).
7. Click **Close**. (The same screen has an **Install SSMS** button, which opens the page you need in part B.)

The Basic installation uses **Windows authentication**: you sign in to SQL Server as your Windows user, with no
separate password. The Windows user who installs SQL Server becomes its administrator, so install it while signed in
as the user who will run the app.

## Part B: Install SSMS

SSMS (SQL Server Management Studio) is the program you use to look at the database and run the scripts.

1. Go to Microsoft's **Download SQL Server Management Studio (SSMS)** page and download the installer.
2. Run it and click **Install**. Wait until it finishes.
3. Restart the PC if the installer asks you to.

## Part C: Connect to `.\SQLEXPRESS`

1. Open the Start menu, type **SSMS** and open **SQL Server Management Studio**.
2. The **Connect to Server** window opens. (If it doesn't, click **Connect > Database Engine** in Object Explorer.)
3. Fill it in:

   | Field | Value |
   |---|---|
   | Server type | Database Engine |
   | Server name | `.\SQLEXPRESS` (a dot, a backslash, then SQLEXPRESS) |
   | Authentication | Windows Authentication |
   | Trust server certificate | **ticked** (newer SSMS versions ask for encryption by default, and SQL Server Express uses its own certificate) |

4. Click **Connect**.

It worked if **Object Explorer** on the left shows your server with folders such as **Databases** and **Security**
under it. The dot in `.\SQLEXPRESS` means "this PC".

## Part D: Run the scripts, in order

The scripts are in the project's `SQL Scripts` folder. Run them **one at a time, in number order**. For each script:

1. Click **File > Open > File...** (or press **Ctrl+O**), go to the `SQL Scripts` folder and open the script.
   It opens in a new query window.
2. Check the **database drop-down** on the toolbar (it shows the current database, next to the **Execute** button).
   Choose the database given in the table below.
3. Make sure no text is highlighted in the query window. If some text is highlighted, SSMS runs only that part.
4. Press **F5** (or click **Execute**).
5. Read the **Messages** tab at the bottom of the window. Red text means an error: see part G.

| # | Script | Database to select | What it does | Success looks like |
|---|---|---|---|---|
| 1 | `01_CreateDatabase.sql` | **master** | Creates `AIWealthSimulatorDB` if it does not exist, and switches on read-committed snapshot | "Commands completed successfully." Right-click **Databases** in Object Explorer, choose **Refresh**, and `AIWealthSimulatorDB` appears |
| 2 | `02_CreateTables.sql` | **AIWealthSimulatorDB** | **Deletes every table and all its data**, then creates the 21 tables, the view and the sequence again | "Commands completed successfully." After a refresh, **AIWealthSimulatorDB > Tables** lists 21 tables |
| 3 | `03_SeedDemoData.sql` | **AIWealthSimulatorDB** | Loads the synthetic demo data: 12 fund schemes, 15 stocks and about 26,400 NAV rows. It takes a few seconds | The **Results** tab shows one row: **Users 11, Clients 9, NavRows** (see below) and **Transactions 54** |
| 4 | `04_StoredProcedures.sql` | **AIWealthSimulatorDB** | Creates the seven stored procedures | "Commands completed successfully." **AIWealthSimulatorDB > Programmability > Stored Procedures** lists seven `dbo.usp_...` procedures after a refresh |
| 5 | `05_SampleQueries.sql` | **AIWealthSimulatorDB** | Optional, read-only queries to explore the data | See "Check the data" below |

Notes:

- Scripts 02 to 05 start with `USE AIWealthSimulatorDB;`, so they switch to the right database by themselves even if
  you forget step 2. Script 01 has no `USE`, so run it with **master** selected.
- **NavRows** is 27 (12 fund schemes and 15 stocks) times the number of weekdays from 2 January 2023 to today. On
  30 September 2026 it was 26,406. It grows by 27 each weekday.
- **From a terminal instead of SSMS**, `sqlcmd` needs `-I` (quoted identifiers on, which the filtered unique indexes
  need) as well as `-C` (trust the server's certificate). SSMS turns quoted identifiers on by itself.

  ```powershell
  sqlcmd -S .\SQLEXPRESS -E -C -I -i "SQL Scripts\01_CreateDatabase.sql"
  foreach ($f in "02_CreateTables", "03_SeedDemoData", "04_StoredProcedures") {
      sqlcmd -S .\SQLEXPRESS -E -C -I -d AIWealthSimulatorDB -i "SQL Scripts\$f.sql"
  }
  ```
- Script 03 runs as one transaction. If it stops with an error, nothing is saved, so you can fix the problem and run
  it again.
- **To reset the demo data later**, run 02, then 03, then 04 again. Stop the app first. Script 03 on its own will fail
  if the data is already there, because it needs empty tables.

### Check the data with `05_SampleQueries.sql`

The script has ten numbered queries. **Highlight one query with the mouse and press F5** to run just that one.

| Query | Highlight | You should see |
|---|---|---|
| 1 | the `SELECT` under `-- 1.` | 9 rows, from AIW100001 Priya Sharma to AIW100009 Rohan Kapoor |
| 9 | from `DECLARE @Total INT;` to `SELECT @Total AS TotalMatches;` | Rohan Kapoor and Vikram Mehta (the Joint accounts), then **TotalMatches 2** |
| 10 | the line `EXEC dbo.usp_GetAdminDashboardCounts;` | TotalClients **9**, AwaitingVerification **2**, IncompleteOnboarding **2**, ChangesRequested **1**, Verified **1**, InvestmentReady **2**, Rejected **1** |
| 10 | the line `EXEC dbo.usp_Report_OnboardingFunnel;` | Registered **9**, Started onboarding **8**, Submitted **7**, Verified **3**, Investment ready **2** |

If these numbers match, the database is ready. Go to part F.

## Part E: Restore the backup instead (optional)

Instead of part D, you can restore `Database\AIWealthSimulatorDB.bak`, which already contains the same demo database.
**This only works on SQL Server 2025 or newer**, because the backup was made on SQL Server 2025. On 2019 or 2022, use
part D.

> **For now, use part D.** The backup was taken on 28 September 2026, before version 1.2 added the stocks. It has no
> `InstrumentType` column and no stocks, so the current app can't read its catalogue. Part E works again once the
> backup is remade.

1. Stop the app if it is running.
2. Copy `Database\AIWealthSimulatorDB.bak` to `C:\Temp` (create the folder if needed). SQL Server often cannot read
   files inside your own user folders.
3. In SSMS Object Explorer, right-click **Databases** and choose **Restore Database...**.
4. Under **Source**, choose **Device**. Click the **...** button, click **Add**, choose `C:\Temp\AIWealthSimulatorDB.bak`
   and click **OK**.
5. Check that **Destination > Database** says `AIWealthSimulatorDB`.
6. If the database already exists, open the **Options** page on the left and tick **Overwrite the existing database
   (WITH REPLACE)** and **Close existing connections to destination database**.
7. Click **OK**. SSMS says the database was restored successfully.
8. Run query 10 from `05_SampleQueries.sql` (part D) to check the numbers.

There is also a T-SQL version (`RESTORE DATABASE ... WITH MOVE`) in [../DATABASE.md](../DATABASE.md), section 8.2.
The backup's NAV history ends on the day it was taken; the app adds the missing days when it starts.

## Part F: Run the app and check it uses SQL Server

1. Install the **.NET 10 SDK** from Microsoft's .NET download page (the project targets `net10.0`). To check, open
   PowerShell and type `dotnet --version`. It should start with `10`.
2. In PowerShell, go to the project folder (the one with `AIWealthSimulator.csproj`), for example:

   ```powershell
   cd "C:\Projects\AIWealthSimulator"
   dotnet run
   ```

   The first run downloads the `Microsoft.Data.SqlClient` package, so it needs the internet.
3. Wait for the line `Now listening on: http://localhost:5153` and open that address in your browser.
4. Sign in. Admins use `admin@aiwealth.local` or `verifier@aiwealth.local` with the password `Admin@123`. Clients use,
   for example, `demo@aiwealth.local` with `Demo@1234`. The full list is in [../DATABASE.md](../DATABASE.md), section 5.1.
5. To stop the app, press **Ctrl+C** in the PowerShell window.

### Is it really using SQL Server?

By default (`Data:Mode` is `Auto`), the app tries SQL Server for 3 seconds when it starts. If it cannot connect, it
quietly uses built-in demo data instead. So check:

| Check | SQL Server | Demo data |
|---|---|---|
| The top of every page | no banner | a banner: **"Demo data. SQL Server isn't connected, so the built-in demo data is in use. Changes last until the server stops."** |
| Open `http://localhost:5153/health/details` | `"dataMode":"sql"` | `"dataMode":"demo"` |
| The PowerShell window when the app starts | `Data: SQL Server` | `Data: built-in demo data (changes last until the server stops)` |

A final proof, which you can show in the viva: sign in as `admin@aiwealth.local`, open any client, then run this in SSMS:

```sql
SELECT TOP (5) Action, Details, CreatedAt FROM dbo.AdminActivityLog ORDER BY ActivityId DESC;
```

The top row is a new `ViewedClient` entry ("Opened the ... tab."), written by the app a moment ago.

If you see the demo banner, the app could not open `AIWealthSimulatorDB`. Stop the app, fix the cause using part G,
and start it again. The data mode is only chosen at start-up.

## Part G: Troubleshooting

### The instance name is different

Symptoms: SSMS cannot connect to `.\SQLEXPRESS` ("A network-related or instance-specific error"), or the app shows
the demo banner although SQL Server is installed.

1. Find the real name. Open the Start menu, type **services** and open **Services**. Look for **SQL Server (NAME)**.
   The part in brackets is the instance name. `MSSQLSERVER` means the default instance, which you connect to as just
   `.` (a dot) or `localhost`.
2. Make sure that service's **Status** is **Running**. If not, right-click it and choose **Start**.
3. Connect SSMS with the right name, for example `.\SQLEXPRESS01`, or `.` for the default instance.
4. Tell the app the new name **without editing `appsettings.json`**. In the project folder, run either:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:WealthDb" "Server=.\SQLEXPRESS01;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True"
   ```

   or, for the current PowerShell window only:

   ```powershell
   $env:ConnectionStrings__WealthDb = "Server=.\SQLEXPRESS01;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True"
   dotnet run
   ```

### "Login failed for user 'PCNAME\yourname'"

SQL Server knows nothing about your Windows user. This happens when someone else installed SQL Server.

- Easiest: sign in to Windows as the user who installed SQL Server.
- Or ask that user to add you. In SSMS: **Security > Logins**, right-click, **New Login...**, enter your Windows user
  (`PCNAME\yourname`), open **Server Roles**, tick **sysadmin** (fine on your own development PC), click **OK**.
  The same in T-SQL:

  ```sql
  CREATE LOGIN [PCNAME\yourname] FROM WINDOWS;
  ALTER SERVER ROLE sysadmin ADD MEMBER [PCNAME\yourname];
  ```

The app signs in as whoever runs `dotnet run`, so that Windows user needs the login too.

### "The certificate chain was issued by an authority that is not trusted"

In the SSMS **Connect to Server** window, tick **Trust server certificate** and connect again. The app's connection
string already has `TrustServerCertificate=True`.

### "Cannot open database "AIWealthSimulatorDB" requested by the login"

SQL Server is running, but the database is not there, or you are looking at a different instance.

1. In SSMS, run `SELECT name FROM sys.databases;` on the instance in your connection string.
2. If `AIWealthSimulatorDB` is missing, run scripts 01 to 04 (part D) or restore the backup (part E) **on that same
   instance**.
3. If you restored it under another name, restore it again as `AIWealthSimulatorDB`.

With `Data:Mode` set to `Auto`, the app does not show this error; it shows the demo banner instead.

### "Exclusive access could not be obtained because the database is in use"

This happens during a restore (or a script) when something else is connected to the database.

1. Stop the app (**Ctrl+C** in its PowerShell window).
2. Close other SSMS query windows that use `AIWealthSimulatorDB`, and select **master** in the drop-down.
3. In the SSMS restore window, tick **Close existing connections to destination database** on the **Options** page.
   Or, in T-SQL, run this before the restore:

   ```sql
   USE master;
   ALTER DATABASE AIWealthSimulatorDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
   ```

   A restore finishes with the database back in normal (multi-user) mode, because the restored copy is multi-user.
   If you do not restore after all, run `ALTER DATABASE AIWealthSimulatorDB SET MULTI_USER;`.

### Other script errors

| Message | Cause | Fix |
|---|---|---|
| `Database 'AIWealthSimulatorDB' does not exist` when running 02 | 01 was not run | Run 01 with **master** selected, then 02 |
| `Invalid object name 'dbo.Roles'` (or another table) when running 03 | 02 was not run | Run 02, then 03 |
| `Violation of PRIMARY KEY constraint 'PK_Roles'` when running 03 | The demo data is already there | Run 02 (it empties the tables), then 03 |
| `Could not find stored procedure 'dbo.usp_...'` in 05 or in the app | 04 was not run | Run 04 |
| An error about the backup's version when restoring | The backup is from SQL Server 2025 and your server is older | Use the scripts (part D) instead |
| The restore cannot find or open the `.bak` file | SQL Server's service cannot read that folder | Copy the file to `C:\Temp` and pick it from there |
| The restore says it cannot create the `.mdf` or `.ldf` file | Your DATA folder has a different path | Use the T-SQL restore in [../DATABASE.md](../DATABASE.md) section 8.2, with the path from `SELECT SERVERPROPERTY('InstanceDefaultDataPath');` |
