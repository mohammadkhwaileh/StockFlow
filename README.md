# StockFlow | Inventory & sales

Preview an inter-warehouse transfer, confirm it and reconcile the balances. Track sales, purchases, partial payments and returns in a shared ledger.

![Application preview](Screenshots/StockFlow.jpg)

## Launch

Run run.cmd with a .NET 10 SDK and SQL Server LocalDB on Windows. Browse to http://127.0.0.1:5211 after startup. The first launch migrates and seeds Portfolio_StockFlow_Studio. For Docker Compose, review the SQL Server Developer license first. The compose file specifies ACCEPT_EULA=Y. Set SQL_PASSWORD in your environment and run docker compose up --build. Use one launch method at a time.

## Walkthrough

Sign in as admin, sales or ops. Open Simulator, select a product and two different warehouses and run Simulate. Review transfer opens the confirmation step. Check both balances afterwards. Try a sale, record its outstanding payment and create a return against a paid invoice. Export reports to Excel or print an invoice.

The ledger links products to movements and invoices. Return quantities are limited by the original sale. Each invoice represents one product and uses whole USD. The simulation is a preview and the server checks availability again on submission.

Use the account menu to switch roles. Shared local demo password is Portfolio!26. Keep this app local.

## Architecture

Angular signals and Tailwind CSS → ASP.NET Core endpoints → MediatR query and command handlers → EF Core and SQL Server. The API keeps persistence, domain rules and endpoints in separate files within one assembly. SQL application locks serialize demo writes. SignalR notifies clients after changes.

See /swagger for API documentation. POST /api/login accepts loginName and password. Include X-Portfolio: demo on POST requests and a bearer token for protected routes. GET /api/workspace returns role-specific data. POST /api/commands submits actions. See smoke.mjs for payload examples. Run dotnet test Tests for unit tests.

## Rebuild the Angular client

The compiled client is included in Api/wwwroot. To rebuild after editing the source, run the following from the repository root with Node.js 22.12+ and pnpm installed.

    cd Web
    pnpm install --frozen-lockfile
    pnpm run build
    cd ..

## Warehouse transfer preview

![Transfer simulator](Screenshots/Transfer.jpg)

