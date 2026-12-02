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
| POST | `/api/auth/refresh` | Body `{ refreshToken }`. Rotates the refresh token and returns a new token pair; replaying a rotated token revokes all of the user's sessions |
| POST | `/api/auth/logout` | Body `{ refreshToken }`. Revokes that refresh token |
| GET | `/api/auth/me` | Profile of the user in the access token |
| GET, POST | `/api/vendors` | Vendor list and create. Create requires actingUserId, contact details, and initial Vendor Admin credentials; generates code and initial checklist |
| GET | `/api/vendors/{id}` | Vendor details and checklist |
| POST | `/api/vendors/{id}/admins` | Super Admin creates a Vendor Admin for an active vendor |
| GET, POST | `/api/customers` | Canonical customer list and create |
| GET | `/api/brand-accounts` | Vendor accounts linked to canonical customers |
| GET, POST | `/api/locations` | Site list and create |
| GET, POST | `/api/assets` | Equipment list and create; `installDate` and `warrantyEndDate` are optional and remain unknown when omitted |
| GET | `/api/tickets?actingUserId={id}` | Role-scoped ticket list, live SLA state; optional ownerCoordinatorId, assignedTechnicianId, vendorId, unclaimedOnly, myClaimed, status filters |
| POST | `/api/tickets` | Raise ticket; requires actingUserId, site, asset, title, description, priority; API generates ticket number and SLA deadlines |
| GET | `/api/tickets/{id}?actingUserId={id}` | Scoped details, owner, assignee, assigned by, and role-filtered comments |
| PATCH | `/api/tickets/{id}` | Update priority or perform a status step using the same lifecycle rules as `POST /api/tickets/{id}/status`; assignment uses the dedicated assign route |
| POST | `/api/tickets/{id}/reopen` | End User reopens a closed ticket from their own customer; restores status and technician availability |
| GET | `/api/tickets/{id}/technician-suggestions?actingUserId={id}` | Active technicians ranked by specialty match then open workload |
| POST | `/api/tickets/{id}/assign` | Assign an active technician to an Open or Assigned ticket. Super Admin, matching Vendor Admin, or the owning Coordinator may assign; an unclaimed ticket is atomically claimed and assigned by a Coordinator. OffDuty, inactive, or ineligible technicians are rejected. |
| POST | `/api/tickets/{id}/status` | Role-scoped lifecycle step; resolution requires 5–5000 character notes. Only the owning Coordinator can close a Resolved ticket after confirming resolution review; Super Admin closure requires a 5–500 character override reason and is audited. |
| POST | `/api/tickets/{id}/claim` | Atomically claim an unowned, non-closed ticket; body: `{ "coordinatorId": 12 }` |
| POST | `/api/tickets/{id}/takeover` | Transfer ticket ownership with a required 5–500 character reason; body: `{ "coordinatorId": 12, "reason": "..." }` |
| POST | `/api/tickets/{id}/comments` | Add ticket comment; `commentType` selects the purpose independently of `isInternalOnly` visibility |
| GET | `/api/technicians?actingUserId={id}&vendorId={id}` | Role-scoped technician roster |
| POST | `/api/technicians` | Create technician; active vendor, strong password, unique email/code; accepts actingUserId, firstName, lastName, email, password, phoneNumber, vendorId, specialisation, optional employeeCode |
| PATCH | `/api/technicians/{id}/availability` | Technician manages their own availability; matching Vendor Admin or Super Admin may manage the technician. Body: `{ "actingUserId": 12, "availability": "Available" }` or `"OffDuty"`; `OnJob` is derived from active assignments and cannot be set manually. |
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

## Authentication

Login and signup return `{ user, accessToken, accessTokenExpiresAt, refreshToken, refreshTokenExpiresAt }`. Send `Authorization: Bearer <accessToken>` on every other request; only `/api/health`, login, signup, refresh and logout are anonymous. Access tokens are HS256 JWTs valid for 15 minutes and carry `sub`, `email`, `role`, `vendor_id` and `customer_id` claims. Refresh tokens are opaque, valid for 7 days, stored only as SHA-256 hashes, and rotated on every use.

Configure the signing key with the `Jwt__SigningKey` environment variable (at least 32 bytes). Without it the API generates an ephemeral key at startup, so access tokens stop validating after a restart and clients fall back to the refresh endpoint.

Acting user fields (`actingUserId`, `ActingUserId`, `CoordinatorId`, `AuthorUserId`, `UserId`, `CompletedByUserId`, `RaisedByUserId`, form `uploadedByUserId`) are still accepted for compatibility, but they must equal the token's `sub`, otherwise the request is rejected with 403. Omitted `ActingUserId`, `AuthorUserId` and `CoordinatorId` body fields are filled in from the token.

### Role-based access

Role policies come from the token's `role` claim (`Security/RolePolicies.cs`, applied with `[Authorize(Policy = ...)]` on controllers). Endpoints not listed here check the actor's role and scope in their service class under `Services/` (tickets, customers, locations, assets, technicians, coordinators, onboarding mutations, vendor creation).

| Endpoint | Allowed roles |
|---|---|
| `GET /api/vendors` | All roles; contact name/email/phone only for Super Admin, Vendor Admin, Service Coordinator |
| `GET /api/vendors/{id}` | Super Admin; Vendor Admin and Service Coordinator for their own vendor |
| `PATCH /api/vendors/{id}`, `POST /api/customers`, `GET /api/audit`, `GET /api/dashboard/summary` | Super Admin |
| `GET/POST /api/imports`, `PATCH /api/imports/{id}`, `POST /api/imports/{id}/commit` | Super Admin; Vendor Admin for their own vendor's jobs |
| `GET /api/duplicates`, `POST /api/duplicates/{id}/decision` | Super Admin; Vendor Admin for their own vendor's candidates |
| `GET /api/onboarding` | Super Admin; Vendor Admin for their own vendor's checklist |

Role and vendor claims are fixed when the access token is issued, so a role or vendor change takes effect within 15 minutes (on the next refresh).

## Code layout (HvacConnect.Api)

Layered MVC: **Controller → Service → Repository / Unit of Work → EF Core → PostgreSQL**. Routes and JSON shapes are unchanged from the earlier minimal-API version.

| Folder | What lives there |
|---|---|
| `Program.cs` | Startup only; calls the extension methods below |
| `Extensions/` | DI registration (`AddPersistence`, `AddJwtAuthentication`, `AddApplicationServices`, `AddApiControllers`, `AddSwaggerDocumentation`) and the middleware pipeline |
| `Config/` | Typed settings: `JwtOptions` (`Jwt` section), database connection name |
| `Security/` | `JwtTokenService` (access tokens), `RefreshTokenService` (rotating refresh tokens), `HvacClaims`, `RolePolicies` |
| `Filters/` | `ActorBindingFilter`: checks or fills `actingUserId`-style fields from the signed-in user (403 on mismatch) |
| `Controllers/` | One thin controller per resource; `ApiControllerBase` maps service results to HTTP status codes |
| `Services/` (+ `Interfaces/`) | Business rules, one service per area; return `ServiceResult<T>` instead of HTTP types |
| `Models/Requests`, `Models/Responses` | Request records and response DTOs |
| `Mapping/` | Entity → DTO conversions |
| `Common/` | `ServiceResult<T>` / `ServiceError` |

Repositories live in `HvacConnect.Infrastructure/Repositories` (`IRepository<T>`, `IUserRepository`, `IUnitOfWork`). Repositories are queryable, so services compose LINQ that EF Core still turns into one SQL query.

To add an endpoint: add request/response models, add a method to the service interface and implementation, then add a controller action that calls it and returns `ToActionResult(...)`.
