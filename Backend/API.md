# HVAC Connect HTTP API

Run the service from the repository root:

```powershell
dotnet run --project Backend/src/HvacConnect.Api
```

The API listens on `http://localhost:5000` by default and applies database migrations at startup. Configure `ConnectionStrings:DefaultConnection` or `ConnectionStrings__DefaultConnection` for PostgreSQL. To load demo records, run the console app's seed workflow once. The frontend client reads `window.HVAC_API_URL` before `Frontend/js/api.js` loads; its default is `http://localhost:5000/api`.

## Routes

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/health` | Liveness |
| POST | `/api/auth/login` | `{ "email": "...", "password": "..." }`; verifies the stored password hash and returns a user DTO |
| POST | `/api/auth/signup` | `{ "name": "...", "email": "...", "password": "..." }`; creates an active End User account and returns a user DTO |
| GET | `/api/auth/me/{id}` | Load public user profile |
| GET, POST | `/api/vendors` | Vendor list and create |
| GET | `/api/vendors/{id}` | Vendor details and checklist |
| GET, POST | `/api/customers` | Canonical customer list and create |
| GET | `/api/brand-accounts` | Vendor accounts linked to canonical customers |
| GET, POST | `/api/locations` | Site list and create |
| GET, POST | `/api/assets` | Equipment list and create |
| GET | `/api/tickets` | Ticket list; filters: ownerCoordinatorId, assignedTechnicianId, vendorId, unclaimedOnly, status |
| POST | `/api/tickets` | Create ticket |
| GET | `/api/tickets/{id}` | Ticket with comments |
| PATCH | `/api/tickets/{id}` | Update status, priority, technician assignment, or resolution notes |
| POST | `/api/tickets/{id}/claim` | Atomically claim an unowned, open dispatch ticket; body: `{ "coordinatorId": 12 }` |
| POST | `/api/tickets/{id}/takeover` | Transfer ticket ownership with a required 5–500 character reason; body: `{ "coordinatorId": 12, "reason": "..." }` |
| POST | `/api/tickets/{id}/comments` | Add ticket comment |
| GET | `/api/technicians?vendorId={id}` | Technician roster, optionally filtered by vendor |
| POST | `/api/technicians` | Create technician; accepts firstName, lastName, email, password, phoneNumber, vendorId, specialisation, and optional employeeCode |
| GET | `/api/coordinators?vendorId={id}` | Service coordinator roster, optionally filtered by vendor |
| POST | `/api/coordinators` | Create service coordinator; accepts firstName, lastName, email, password, phoneNumber, and vendorId |
| GET, POST | `/api/imports` | Import history and multipart CSV/XLSX upload with row staging |
| PATCH | `/api/imports/{id}` | Save mapping and import stage |
| POST | `/api/imports/{id}/commit` | Commit validated customer, location, or asset rows |
| GET | `/api/comments` | Ticket comments |
| GET, PATCH | `/api/onboarding` | Vendor onboarding checklist and task updates |
| GET | `/api/duplicates` | Pending duplicate review queue |
| POST | `/api/duplicates/{id}/decision` | Save duplicate review decision |
| GET | `/api/audit` | Recent site history events |
| GET | `/api/dashboard/summary` | Aggregate dashboard counters |

Enums are accepted as their C# enum names (for example `"High"`, `"InProgress"`, and `"Chiller"`). Create and update endpoints return the persisted entity or DTO; invalid relationships and duplicate keys are reported by ASP.NET's standard error response.

The API currently provides login verification but does not issue access tokens or enforce authorization policies. Treat it as a development integration host; before exposing it beyond a trusted environment, add token/session authentication, role and tenant authorization, request validation, and production secrets management.
