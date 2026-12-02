/**
 * HVAC Connect — Central Data Store
 * Holds the records loaded from the HVAC Connect API and the helpers that change them through the API.
 */

const Store = {
    // Every collection is filled from the API by loadFromApi() right after login.
    vendors: [],
    customers: [],
    brandAccounts: [],
    locations: [],
    locationHistory: [],
    assets: [],
    technicians: [],
    coordinators: [],
    tickets: [],
    ticketComments: [],
    repairHistory: [],
    duplicateCandidates: [],
    importJobs: [],
    onboardingChecklists: [],
    auditLogs: [],
    /* --- MUTATION METHODS --- */

    async loadFromApi() {
        if (!window.HvacApi) return;
        const currentUser = Auth.getCurrentUser();
        const actingUserId = currentUser?.id;
        // Only request what the API authorizes for this role; a 403 would otherwise fail the whole load.
        const role = currentUser?.roleKey;
        const canViewStaff = ["superadmin", "vendoradmin", "coordinator"].includes(role);
        const canViewCoordinators = ["superadmin", "vendoradmin"].includes(role);
        const canManageData = ["superadmin", "vendoradmin"].includes(role);
        const isSuperAdmin = role === "superadmin";
        const none = () => Promise.resolve([]);
        const [vendors, customers, brandAccounts, locations, assets, technicians, coordinators, tickets, comments, imports, duplicates, audit, onboarding] = await Promise.all([
            HvacApi.vendors(), HvacApi.customers(actingUserId), HvacApi.brandAccounts(actingUserId), HvacApi.locations(actingUserId), HvacApi.assets(actingUserId),
            canViewStaff ? HvacApi.technicians(null, actingUserId) : none(), canViewCoordinators ? HvacApi.coordinators(null, actingUserId) : none(),
            HvacApi.tickets({ actingUserId }), HvacApi.comments(actingUserId),
            canManageData ? HvacApi.imports() : none(), canManageData ? HvacApi.duplicates() : none(),
            isSuperAdmin ? HvacApi.audit() : none(), canManageData ? HvacApi.onboarding() : none()
        ]);
        const pretty = value => String(value || "").replace(/([a-z])([A-Z])/g, "$1 $2").replaceAll("_", " ");
        const dateText = value => value ? new Date(value).toLocaleString() : "";
        const vendorById = new Map(vendors.map(v => [v.id, v]));
        const customerById = new Map(customers.map(c => [c.id, c]));
        const locationById = new Map(locations.map(x => [x.id, x]));
        const assetById = new Map(assets.map(x => [x.id, x]));
        const userById = new Map(technicians.map(x => [x.id, x]));

        this.vendors = vendors.map(v => {
            const phaseMap = { Phase1_Coexist: "Phase 1 · Coexist", Phase2_Planning: "Phase 2 Cutover Planning",
                Phase2_Cutover: "Phase 2 Cutover Planning", Completed: "Fully Unified" };
            const phase = phaseMap[v.onboardingPhase] || pretty(v.onboardingPhase);
            const phase2 = v.onboardingPhase.startsWith("Phase2");
            const completed = v.onboardingPhase === "Completed";
            return { dbId: v.id, id: v.vendorCode, name: v.brandName, region: v.region,
                status: completed ? "Fully Unified Vendor" : phase2 ? "Phase 2" : pretty(v.status), phase, progress: "0%",
                phase1Approved: phase2 || completed, phase2Approved: completed, fullyUnified: completed,
                contact: [v.primaryContactName, v.primaryContactEmail].filter(Boolean).join(" ( ") + (v.primaryContactEmail ? ")" : ""), sitesCount: 0 };
        });
        this.customers = customers.map(c => ({ dbId: c.id, id: c.canonicalCode, name: c.customerName, type: pretty(c.customerType),
            primaryContact: c.primaryContactName || "", email: c.primaryContactEmail || "", phone: c.primaryContactPhone || "",
            address: c.billingAddress || "", accountsCount: 0, status: pretty(c.status) }));
        this.brandAccounts = brandAccounts.map(a => ({ dbId: a.id, canonicalId: a.canonicalCode,
            vendorId: a.vendorCode, vendorName: a.vendorName, localAccountNo: a.localAccountNumber, status: a.accountStatus }));
        this.customers.forEach(c => c.accountsCount = this.brandAccounts.filter(a => a.canonicalId === c.id).length);
        this.locations = locations.map(s => ({ dbId: s.id, id: s.siteCode, name: s.siteName, customerId: customerById.get(s.canonicalCustomerId)?.canonicalCode || "",
            customerName: s.customerName, vendorId: vendorById.get(s.primaryVendorId)?.vendorCode || "", vendorName: s.vendorName || "Pending assignment",
            city: [s.city, s.state].filter(Boolean).join(", "), address: [s.addressLine, s.city, s.state, s.postalCode].filter(Boolean).join(", "),
            timezone: s.timeZone || "", operatingHours: s.operatingHours || "Not provided", accessNotes: s.accessInstructions || "No access notes provided.",
            assetCount: 0, status: s.isActive ? "Active" : "Inactive" }));
        const locCodeById = new Map(this.locations.map(s => [s.dbId, s.id]));
        const assetCategoryLabel = category => category ? (({ RooftopUnit: "Rooftop Unit", WalkInCoolerFreezer: "Walk-in Cooler/Freezer", RefrigerationRack: "Refrigeration Rack" })[category] || pretty(category)) : "";
        const today = new Date().toISOString().slice(0, 10);
        this.assets = assets.map(a => ({ dbId: a.id, id: a.assetTag, category: assetCategoryLabel(a.category),
            categoryCode: a.assetTag.split("-")[0], manufacturer: a.manufacturer, model: a.modelNumber || "", serial: a.serialNumber || "",
            siteId: locCodeById.get(a.siteLocationId) || "", locationName: a.locationName, refrigerant: a.refrigerantType || "",
            installDate: a.installDate || "", warrantyEnd: a.warrantyEndDate || "",
            warrantyState: a.warrantyState || (a.warrantyEndDate ? (a.warrantyEndDate < today ? "Expired" : "Active") : "Unknown"),
            status: pretty(a.status) }));
        this.technicians = technicians.map(t => ({ dbId: t.id, id: t.employeeCode || `USER-${t.id}`, name: `${t.firstName} ${t.lastName}`.trim(), email: t.email,
            vendorId: vendorById.get(t.vendorId)?.vendorCode || "", vendorName: t.vendorName || "", specialization: t.specialisation || "",
            activeTickets: 0, status: t.isActive ? "Active" : "Inactive", availability: pretty(t.availabilityStatus), phone: t.phoneNumber || "" }));
        this.coordinators = coordinators.map(c => ({ dbId: c.id, name: `${c.firstName} ${c.lastName}`.trim(), email: c.email,
            phone: c.phoneNumber || "", vendorId: vendorById.get(c.vendorId)?.vendorCode || c.vendorCode || "",
            vendorName: c.vendorName || "", status: c.isActive ? "Active" : "Inactive" }));
        const techById = new Map(technicians.map(t => [t.id, t]));
        this.tickets = tickets.map(t => {
            const tech = techById.get(t.assignedTechnicianId);
            return { dbId: t.id, id: t.ticketNumber, title: t.title, customerId: customerById.get(t.canonicalCustomerId)?.canonicalCode || "",
                customerName: t.customerName, siteId: t.siteCode, locationName: t.locationName, assetId: t.assetTag,
                // Asset details come with the ticket itself, so they show even when the asset list is scoped away from this user.
                assetName: [t.assetManufacturer ?? assetById.get(t.assetEquipmentId)?.manufacturer, t.assetModel ?? assetById.get(t.assetEquipmentId)?.modelNumber].filter(Boolean).join(" ") || "Not recorded",
                assetType: assetCategoryLabel(t.assetCategory ?? assetById.get(t.assetEquipmentId)?.category),
                assetManufacturer: t.assetManufacturer ?? assetById.get(t.assetEquipmentId)?.manufacturer ?? "",
                assetModel: t.assetModel ?? assetById.get(t.assetEquipmentId)?.modelNumber ?? "",
                assetSerial: t.assetSerial ?? assetById.get(t.assetEquipmentId)?.serialNumber ?? "",
                assetRefrigerant: t.assetRefrigerant ?? assetById.get(t.assetEquipmentId)?.refrigerantType ?? "",
                vendorId: vendorById.get(t.vendorId)?.vendorCode || "", vendorName: t.vendorName || "", priority: pretty(t.priority),
                slaState: ({ WithinSLA: "Within SLA" })[t.slaState] || pretty(t.slaState), slaDueText: t.targetResolutionAt ? dateText(t.targetResolutionAt) : "",
                status: ({ InProgress: "In Progress" })[t.status] || pretty(t.status), technicianId: tech?.employeeCode || "", technicianDbId: t.assignedTechnicianId,
                technicianName: t.technicianName || "Unassigned", raisedBy: t.raisedBy || "", raisedByUserId: t.raisedByUserId,
                createdAt: dateText(t.createdAt), createdAtRaw: t.createdAt, description: t.description || "", resolutionNotes: t.resolutionNotes || "", targetResolutionAt: t.targetResolutionAt,
                vendorDbId: t.vendorId, ownerCoordinatorId: t.ownerCoordinatorId, ownerCoordinatorName: t.ownerCoordinator || "",
                claimedAt: t.claimedAt ? dateText(t.claimedAt) : "", assignedAt: t.assignedAt ? dateText(t.assignedAt) : "",
                comments: [] };
        });
        this.ticketComments = comments.map(c => ({ ...c, ticketId: c.ticketId, time: dateText(c.time) }));
        for (const ticket of this.tickets) ticket.comments = this.ticketComments.filter(c => c.ticketId === ticket.id);
        this.technicians.forEach(t => t.activeTickets = this.tickets.filter(x => x.technicianId === t.id && !["Resolved", "Closed"].includes(x.status)).length);
        this.locations.forEach(s => s.assetCount = this.assets.filter(a => a.siteId === s.id).length);
        this.vendors.forEach(v => v.sitesCount = this.locations.filter(s => s.vendorId === v.id).length);
        this.locationHistory = audit.map(a => ({ id: a.id, siteId: locCodeById.get(a.siteLocationId) || a.siteLocationId,
            date: dateText(a.effectiveDate), title: pretty(a.changeType), detail: a.reasonNotes || "Site record updated", type: a.changeType }));
        this.importJobs = imports.map(j => ({ dbId: j.id, id: j.jobCode, vendor: j.vendorName, entity: pretty(j.entityType), fileName: j.originalFileName || "", uploaded: dateText(j.createdAt), status: pretty(j.status), rows: String(j.totalRows),
            errors: String(j.errorRows), totalRows: j.totalRows, validRows: j.validRows, warningRows: j.warningRows, errorRows: j.errorRows, duplicateRows: j.duplicateRows }));
        this.duplicateCandidates = duplicates.map(d => ({ dbId: d.id, id: d.duplicateCode, entityType: pretty(d.entityType), candidateName: d.candidateName,
            existingName: d.existingCustomer, candidateSource: vendorById.get(d.candidateVendorId)?.brandName || "", existingSource: "Canonical customer registry",
            candidateAccountNo: d.accountNumber || "", existingEmail: d.existingEmail || "", existingPhone: d.existingPhone || "", existingAddress: d.existingAddress || "",
            existingAccounts: d.existingAccounts || [], candidateEmail: d.email || "", candidateAddress: d.address || "", candidatePhone: d.phone || "",
            confidenceScore: d.confidenceScore, confidenceLevel: pretty(d.confidenceLevel), matchReason: d.matchReason, importJob: "", status: pretty(d.decision) }));
        this.auditLogs = audit.map(a => ({ dbId: a.id, time: dateText(a.effectiveDate), actor: a.changedByUserId || "System", action: pretty(a.changeType),
            entity: `Location ${locCodeById.get(a.siteLocationId) || a.siteLocationId}`, scope: "Group-wide", outcome: "Success" }));
        const automaticOnboardingCodes = new Set(["vendor_profile", "imports_staged", "duplicates_resolved", "registry_committed", "quality_95"]);
        this.onboardingChecklists = onboarding.map(c => ({ dbId: c.id, id: c.id, vendorId: vendorById.get(c.vendorId)?.vendorCode || c.vendorCode,
            phase: c.phase, task: c.taskDescription, taskCode: c.taskCode, automatic: automaticOnboardingCodes.has(c.taskCode),
            completed: c.isCompleted, by: c.completedByUserId || null }));
        for (const vendor of this.vendors) {
            const tasks = this.onboardingChecklists.filter(x => x.vendorId === vendor.id);
            vendor.progress = tasks.length ? Math.round(tasks.filter(x => x.completed).length / tasks.length * 100) + "%" : "0%";
        }
        this.repairHistory = this.tickets.filter(t => ["Resolved", "Closed"].includes(t.status)).map(t => ({ id: t.id, assetId: t.assetId, ticketId: t.id,
            serviceDate: t.createdAt, serviceType: "Service", title: t.title, status: t.status, priority: t.priority,
            technicianId: t.technicianId, technicianName: t.technicianName, vendorId: t.vendorId, vendorName: t.vendorName,
            findings: t.description, actionTaken: t.resolutionNotes, resolutionNotes: t.resolutionNotes }));
        // Newest first, so a record someone just added appears on the first page.
        this.locations.sort((a, b) => b.dbId - a.dbId);
        this.assets.sort((a, b) => b.dbId - a.dbId);
        // Every queue shows the most recently raised ticket first (creation time, then id as a tie-breaker).
        this.tickets.sort((a, b) => (new Date(b.createdAtRaw) - new Date(a.createdAtRaw)) || (b.dbId - a.dbId));
        this.apiReady = true;
    },

    /** Code of the signed-in end user's customer, or null for staff roles. */
    myCustomerCode() {
        const user = Auth.getCurrentUser();
        if (user?.roleKey !== "enduser") return null;
        return this.customers.find(c => c.dbId === user.customerId)?.id || "";
    },

    /** Locations the signed-in user should see: an end user only sees their own company's sites. */
    visibleLocations() {
        const code = this.myCustomerCode();
        return code === null ? this.locations : this.locations.filter(l => l.customerId === code);
    },

    /** Assets the signed-in user should see: an end user only sees equipment at their own sites. */
    visibleAssets() {
        if (this.myCustomerCode() === null) return this.assets;
        const siteIds = new Set(this.visibleLocations().map(l => l.id));
        return this.assets.filter(a => siteIds.has(a.siteId));
    },

    async createVendor(input) {
        const actor = Auth.getCurrentUser();
        await HvacApi.create("vendors", { actingUserId: actor?.id, brandName: input.name, region: input.region,
            primaryContactName: input.contactName, primaryContactEmail: input.contactEmail, primaryContactPhone: input.contactPhone,
            adminFirstName: input.adminFirstName, adminLastName: input.adminLastName, adminEmail: input.adminEmail, adminPassword: input.adminPassword });
        await this.loadFromApi();
    },

    async createTechnician(input) {
        // vendorDbId is passed directly when the vendor is fixed to the signed-in user's own vendor.
        const vendorDbId = input.vendorDbId || this.vendors.find(v => v.id === input.vendorId || v.name === input.vendorName)?.dbId;
        if (!vendorDbId) throw new Error("Select a registered vendor.");
        await HvacApi.createTechnician({ firstName: input.firstName, lastName: input.lastName, email: input.email,
            password: input.password, phoneNumber: input.phone, vendorId: vendorDbId, specialisation: input.specialization, actingUserId: Auth.getCurrentUser()?.id });
        await this.loadFromApi();
    },

    async createCoordinator(input) {
        const vendorDbId = input.vendorDbId || this.vendors.find(v => v.id === input.vendorId || v.name === input.vendorName)?.dbId;
        if (!vendorDbId) throw new Error("Select an active vendor.");
        await HvacApi.createCoordinator({ firstName: input.firstName, lastName: input.lastName, email: input.email,
            password: input.password, phoneNumber: input.phone || null, vendorId: vendorDbId, actingUserId: Auth.getCurrentUser()?.id });
        await this.loadFromApi();
    },

    async createLocation(input) {
        const customer = this.customers.find(x => x.id === input.customerId || x.name === input.customerName);
        if (!customer) throw new Error("Select a customer that exists in the customer registry.");
        const vendor = this.vendors.find(x => x.id === input.vendorId || x.name === input.vendorName);
        const code = `LOC-${Date.now().toString().slice(-8)}`;
        const actor = Auth.getCurrentUser();
        await HvacApi.create("locations", { siteCode: code, actingUserId: actor?.id, canonicalCustomerId: customer.dbId, primaryVendorId: vendor?.dbId || null,
            siteName: input.name, addressLine: input.addressLine || input.address || "", city: input.city, state: input.state,
            postalCode: input.postalCode, siteContactName: input.siteContactName || null, siteContactPhone: input.siteContactPhone || null,
            accessInstructions: input.accessNotes || null, timeZone: input.timezone || "America/New_York", operatingHours: input.operatingHours || null });
        await this.loadFromApi();
    },

    async createAsset(input) {
        const site = this.locations.find(x => x.id === input.siteId);
        if (!site) throw new Error("Select a location that exists in the site registry.");
        const categories = { "Rooftop Unit": "RooftopUnit", "Chiller": "Chiller", "Boiler": "Boiler",
            "Walk-in Cooler": "WalkInCoolerFreezer", "Walk-in Cooler/Freezer": "WalkInCoolerFreezer",
            "Refrigeration Rack": "RefrigerationRack", "Air Handling Unit": "RooftopUnit" };
        const status = ({ "Maintenance Due": "ServiceReview", "Out Of Service": "Decommissioned", Inactive: "Decommissioned" })[input.status] || input.status;
        const actor = Auth.getCurrentUser();
        await HvacApi.create("assets", { siteLocationId: site.dbId, category: categories[input.category] || input.category,
            manufacturer: input.manufacturer, modelNumber: input.model || null, serialNumber: input.serial || null,
            refrigerantType: input.refrigerant || null, installDate: input.installDate || null, warrantyEndDate: input.warrantyEnd || null, status, actingUserId: actor?.id });
        await this.loadFromApi();
    },

    async updateTechnicianAvailability(technicianId, availability) {
        const actor = Auth.getCurrentUser();
        if (!actor?.id) throw new Error("Sign in before changing technician availability.");
        await HvacApi.updateTechnicianAvailability(technicianId, { actingUserId: actor.id, availability });
        await this.loadFromApi();
    },

    async createTicket(input) {
        const asset = this.assets.find(x => x.id === input.assetId);
        if (!asset) throw new Error("Select an asset from the registry.");
        const site = this.locations.find(x => x.id === asset.siteId);
        const customer = this.customers.find(x => x.id === site?.customerId);
        const vendor = this.vendors.find(x => x.id === site?.vendorId);
        if (!site || !customer) throw new Error("The selected asset must belong to a registered customer location.");
        const user = Auth.getCurrentUser();
        // The API generates the ticket number and SLA deadlines; it returns the created ticket.
        const created = await HvacApi.create("tickets", { ticketNumber: "", actingUserId: user?.id || null, canonicalCustomerId: customer.dbId,
            siteLocationId: site.dbId, assetEquipmentId: asset.dbId, vendorId: vendor?.dbId || null,
            title: input.title, description: input.description || null, priority: input.priority, raisedByUserId: user?.id || null });
        await this.loadFromApi();
        return created;
    },

    async updateTicketRecord(ticketId, changes) {
        const ticket = this.tickets.find(t => t.id === ticketId);
        if (!ticket?.dbId) throw new Error("Ticket could not be found.");
        const status = changes.status && ({ "In Progress": "InProgress" })[changes.status] || changes.status;
        const user = Auth.getCurrentUser();
        if (status && status !== ticket.status) await HvacApi.updateTicketStatus(ticket.dbId, {
            actingUserId: user?.id, status, resolutionNotes: changes.resolutionNotes ?? null
        });
        if (changes.priority) await HvacApi.updateTicket(ticket.dbId, { actingUserId: user?.id, status: null,
            priority: changes.priority, slaState: null, assignedTechnicianId: null, resolutionNotes: null });
        await this.loadFromApi();
        return this.tickets.find(t => t.id === ticketId) || null;
    },

    async claimTicket(ticketId) {
        const ticket = this.tickets.find(t => t.id === ticketId);
        if (!ticket?.dbId) throw new Error("Ticket could not be found.");
        await HvacApi.claimTicket(ticket.dbId, Auth.getCurrentUser()?.id);
        await this.loadFromApi();
    },

    async takeoverTicket(ticketId, reason) {
        const ticket = this.tickets.find(t => t.id === ticketId);
        if (!ticket?.dbId) throw new Error("Ticket could not be found.");
        await HvacApi.takeoverTicket(ticket.dbId, Auth.getCurrentUser()?.id, reason);
        await this.loadFromApi();
    },

    async getTechnicianSuggestions(ticketId) {
        const ticket = this.tickets.find(t => t.id === ticketId);
        if (!ticket?.dbId) throw new Error("Ticket could not be found.");
        return HvacApi.technicianSuggestions(ticket.dbId, Auth.getCurrentUser()?.id);
    },

    async assignTicket(ticketId, technicianDbId) {
        const ticket = this.tickets.find(t => t.id === ticketId);
        if (!ticket?.dbId) throw new Error("Ticket could not be found.");
        await HvacApi.assignTicket(ticket.dbId, { actingUserId: Auth.getCurrentUser()?.id, technicianId: Number(technicianDbId) });
        await this.loadFromApi();
    },

    async addTicket(ticket) {
        await this.createTicket(ticket);
        return this.tickets[0] || null;
    },

    async updateTicketStatus(ticketId, newStatus, message = "", workNotes = "", options = {}) {
        const ticket = this.tickets.find(t => t.id === ticketId);
        if (!ticket?.dbId) return null;
        const statuses = { "In Progress": "InProgress" };
        const actor = Auth.getCurrentUser();
        await HvacApi.updateTicketStatus(ticket.dbId, { actingUserId: actor?.id, status: statuses[newStatus] || newStatus,
            resolutionNotes: workNotes || (newStatus === "Resolved" ? ticket.resolutionNotes : null),
            resolutionReviewed: Boolean(options.resolutionReviewed), adminOverrideReason: options.adminOverrideReason || null });
        if (message) await this.addTicketComment(ticketId, message, false, "WorkNote");
        await this.loadFromApi();
        return this.tickets.find(t => t.id === ticketId) || null;
    },

    async addTicketComment(ticketId, text, isInternal = false, commentType = "UserComment") {
        const user = Auth.getCurrentUser();
        const record = this.tickets.find(t => t.id === ticketId);
        if (!record?.dbId || !user?.id) throw new Error("Ticket could not be found.");
        const saved = await HvacApi.addComment(record.dbId, { authorUserId: user.id, commentText: text, isInternalOnly: isInternal, commentType });
        const comment = { id: saved.id, ticketId, author: user.name, role: user.role, time: new Date(saved.createdAt).toLocaleString(), text, isInternal };
        this.ticketComments.push(comment);
        return comment;
    },

    async resolveDuplicate(candidateId, decision, notes = "") {
        const candidate = this.duplicateCandidates.find(d => d.id === candidateId);
        if (!candidate?.dbId) return false;
        const user = Auth.getCurrentUser();
        const decisionMap = { link: "LinkedToCustomer", merge: "LinkedToCustomer", separate: "KeepSeparate", new: "KeepSeparate", skip: "Skipped", defer: "Deferred" };
        await HvacApi.decideDuplicate(candidate.dbId, { decision: decisionMap[decision] || "Deferred", notes, userId: user?.id || null });
        await this.loadFromApi();
        return true;
    },

    /**
     * Applies the same decision to several duplicate candidates at once.
     * Runs the API calls one at a time (so one bad id doesn't abort the
     * rest) and reloads the Store only once at the end, instead of once
     * per candidate.
     */
    async resolveDuplicatesBulk(candidateIds, decision, notes = "") {
        const user = Auth.getCurrentUser();
        const decisionMap = { link: "LinkedToCustomer", merge: "LinkedToCustomer", separate: "KeepSeparate", new: "KeepSeparate", skip: "Skipped", defer: "Deferred" };
        const apiDecision = decisionMap[decision] || "Deferred";

        let succeeded = 0;
        const failures = [];

        for (const candidateId of candidateIds) {
            const candidate = this.duplicateCandidates.find(d => d.id === candidateId);
            if (!candidate?.dbId) {
                failures.push({ id: candidateId, message: "Not found" });
                continue;
            }
            try {
                await HvacApi.decideDuplicate(candidate.dbId, { decision: apiDecision, notes, userId: user?.id || null });
                succeeded++;
            } catch (error) {
                failures.push({ id: candidateId, message: error.message || "Could not save this decision." });
            }
        }

        if (succeeded > 0) await this.loadFromApi();
        return { succeeded, failures };
    }};

window.Store = Store;

