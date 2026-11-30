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
| POST | `/api/auth/login` | Verifies stored password hash; locks after 5 failed attempts for 15 minutes |
| POST | `/api/auth/signup` | Requires firstName, lastName, email, strong password, companyName, billingAddress; creates a normalized customer and End User in a transaction |
| GET | `/api/auth/me/{id}` | Load public user profile |
| GET, POST | `/api/vendors` | Vendor list and create. Create requires actingUserId, contact details, and initial Vendor Admin credentials; generates code and initial checklist |
| GET | `/api/vendors/{id}` | Vendor details and checklist |
| POST | `/api/vendors/{id}/admins` | Super Admin creates a Vendor Admin for an active vendor |
| GET, POST | `/api/customers` | Canonical customer list and create |
| GET | `/api/brand-accounts` | Vendor accounts linked to canonical customers |
| GET, POST | `/api/locations` | Site list and create |
| GET, POST | `/api/assets` | Equipment list and create |
| GET | `/api/tickets?actingUserId={id}` | Role-scoped ticket list, live SLA state; optional ownerCoordinatorId, assignedTechnicianId, vendorId, unclaimedOnly, myClaimed, status filters |
| POST | `/api/tickets` | Raise ticket; requires actingUserId, site, asset, title, description, priority; API generates ticket number and SLA deadlines |
| GET | `/api/tickets/{id}?actingUserId={id}` | Scoped details, owner, assignee, assigned by, and role-filtered comments |
| PATCH | `/api/tickets/{id}` | Update priority; status changes are routed through console rules |
| POST | `/api/tickets/{id}/reopen` | End User reopens a closed ticket from their own customer; restores status and technician availability |
| GET | `/api/tickets/{id}/technician-suggestions?actingUserId={id}` | Active technicians ranked by specialty match then open workload |
| POST | `/api/tickets/{id}/assign` | Smart-match assignment with actor and vendor checks, account linking, auto-claim, comments, response timestamp, and availability refresh |
| POST | `/api/tickets/{id}/status` | Role-scoped lifecycle step; resolution requires 5–5000 character notes |
| POST | `/api/tickets/{id}/claim` | Atomically claim an unowned, open dispatch ticket; body: `{ "coordinatorId": 12 }` |
| POST | `/api/tickets/{id}/takeover` | Transfer ticket ownership with a required 5–500 character reason; body: `{ "coordinatorId": 12, "reason": "..." }` |
| POST | `/api/tickets/{id}/comments` | Add ticket comment |
| GET | `/api/technicians?actingUserId={id}&vendorId={id}` | Role-scoped technician roster |
| POST | `/api/technicians` | Create technician; active vendor, strong password, unique email/code; accepts actingUserId, firstName, lastName, email, password, phoneNumber, vendorId, specialisation, optional employeeCode |
| GET | `/api/technicians/{id}/schedule?actingUserId={id}` | Authorized technician profile, open jobs by SLA deadline, live SLA state, refreshed availability |
| GET | `/api/coordinators?actingUserId={id}&vendorId={id}` | Role-scoped service coordinator roster |
| POST | `/api/coordinators` | Create service coordinator; accepts actingUserId, firstName, lastName, email, password, phoneNumber, vendorId |
| GET, POST | `/api/imports` | Import history and multipart CSV/XLSX upload with row staging |
| PATCH | `/api/imports/{id}` | Save mapping and import stage |
| POST | `/api/imports/{id}/commit` | Commit validated customer, location, or asset rows |
| GET | `/api/comments` | Ticket comments |
| GET, PATCH | `/api/onboarding` | Vendor onboarding checklist and guarded task completion/edit |
| POST | `/api/vendors/{id}/onboarding` | Add custom Phase 1/2 milestone (5–250 characters) |
| DELETE | `/api/onboarding/{id}?actingUserId={id}` | Remove pending custom milestone only |
| POST | `/api/vendors/{id}/onboarding/approve-phase1` | Approve only after all Phase 1 milestones are complete |
| POST | `/api/vendors/{id}/onboarding/complete` | Mark unified only after approval and all Phase 2 milestones are complete |
| GET | `/api/duplicates` | Pending duplicate review queue |
| POST | `/api/duplicates/{id}/decision` | Apply Accept/Keep Separate/Skip review to customer, site, or asset records; updates row and job state |
| GET | `/api/audit` | Recent site history events |
| GET | `/api/dashboard/summary` | Aggregate dashboard counters |

Enums are accepted as their C# enum names (for example `"High"`, `"InProgress"`, and `"Chiller"`). Create and update endpoints return the persisted entity or DTO; invalid relationships and duplicate keys are reported by ASP.NET's standard error response.

Acting user IDs are accepted in request bodies/query strings because this API does not yet issue access tokens. These IDs support console-compatible scope checks but are not trustworthy identity proof. Add token/session authentication and derive the actor from authenticated claims before exposing the API beyond a trusted development environment.
