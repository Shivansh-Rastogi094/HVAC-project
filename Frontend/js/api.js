/* HVAC Connect API client. Configure window.HVAC_API_URL before this file when hosted separately. */
(() => {
    const base = (window.HVAC_API_URL || "http://localhost:5000/api").replace(/\/$/, "");
    // Login, signup, refresh and logout are anonymous; a 401 there is a real failure, not an expired access token.
    const isAuthPath = path => /^\/auth\/(login|signup|refresh|logout)\b/.test(path);

    // Exchange the stored refresh token for a new token pair. Concurrent 401s share one in-flight refresh.
    let refreshing = null;
    const doRefresh = async () => {
        const tokens = window.Auth?.getTokens();
        if (!tokens?.refreshToken) return false;
        try {
            const response = await fetch(`${base}/auth/refresh`, { method: "POST", headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ refreshToken: tokens.refreshToken }) });
            if (!response.ok) {
                // Another tab may have rotated the shared token pair while this request was in flight.
                const latest = window.Auth?.getTokens();
                return Boolean(latest?.refreshToken && latest.refreshToken !== tokens.refreshToken);
            }
            window.Auth.applyAuthResult(await response.json());
            return true;
        } catch (error) {
            return false;
        }
    };
    const refreshTokens = () => {
        if (!refreshing) refreshing = doRefresh().finally(() => { refreshing = null; });
        return refreshing;
    };

    // fetch() cannot report upload progress, so file uploads go through XHR and come back as a normal Response.
    const xhrSend = (url, init) => new Promise((resolve, reject) => {
        const xhr = new XMLHttpRequest();
        xhr.open(init.method || "GET", url);
        Object.entries(init.headers || {}).forEach(([name, value]) => xhr.setRequestHeader(name, value));
        xhr.upload.onprogress = event => { if (event.lengthComputable) window.Loader?.setUploadProgress(event.loaded, event.total); };
        xhr.onload = () => resolve(new Response([204, 205, 304].includes(xhr.status) ? null : xhr.responseText,
            { status: xhr.status, headers: { "Content-Type": xhr.getResponseHeader("Content-Type") || "application/json" } }));
        xhr.onerror = () => reject(new TypeError("Failed to fetch"));
        xhr.send(init.body);
    });

    const loaderLabel = (path, method, isUpload) => /^\/auth\/(login|signup|refresh|me)\b/.test(path) ? "Authenticating…"
        : /^\/auth\/logout\b/.test(path) ? "Signing out…"
        : isUpload ? "Uploading…"
        : method === "DELETE" ? "Deleting…" : method && method !== "GET" ? "Saving…" : "Loading…";

    // Every API call shows the global loading indicator (see js/loader.js) until it settles.
    const request = async (path, options = {}, retried = false) => {
        const isUpload = options.body instanceof FormData;
        if (retried) return send(path, options, retried, isUpload);
        window.Loader?.begin(loaderLabel(path, options.method, isUpload));
        try { return await send(path, options, retried, isUpload); }
        finally { window.Loader?.end(); }
    };

    const send = async (path, options, retried, isUpload) => {
        const accessToken = window.Auth?.getTokens()?.accessToken;
        const init = {
            ...options,
            headers: { ...(isUpload ? {} : { "Content-Type": "application/json" }),
                ...(accessToken && !isAuthPath(path) ? { Authorization: `Bearer ${accessToken}` } : {}),
                ...(options.headers || {}) }
        };
        const response = isUpload ? await xhrSend(`${base}${path}`, init) : await fetch(`${base}${path}`, init);
        if (response.status === 401 && !isAuthPath(path)) {
            if (!retried && await refreshTokens()) return request(path, options, true);
            window.Auth?.handleSessionExpired();
            throw new Error("Your session has expired. Please sign in again.");
        }
        if (!response.ok) {
            const body = await response.json().catch(() => ({}));
            const validationMessage = body.errors ? Object.values(body.errors).flat().join(" ") : "";
            const message = body.detail || body.message || validationMessage || (response.status === 401 ? "Email or password is incorrect." : `API request failed (${response.status})`);
            throw new Error(message);
        }
        return response.status === 204 ? null : response.json();
    };
    window.HvacApi = {
        baseUrl: base,
        request,
        login: (email, password) => request("/auth/login", { method: "POST", body: JSON.stringify({ email, password }) }),
        signup: payload => request("/auth/signup", { method: "POST", body: JSON.stringify(payload) }),
        me: () => request("/auth/me"),
        logout: refreshToken => request("/auth/logout", { method: "POST", keepalive: true, body: JSON.stringify({ refreshToken }) }),
        dashboard: () => request("/dashboard/summary"),
        vendors: () => request("/vendors"),
        // These lists are scoped by the API to what the acting user may see (an end user only gets their own company).
        customers: actingUserId => request(`/customers?actingUserId=${encodeURIComponent(actingUserId || "")}`),
        brandAccounts: actingUserId => request(`/brand-accounts?actingUserId=${encodeURIComponent(actingUserId || "")}`),
        locations: actingUserId => request(`/locations?actingUserId=${encodeURIComponent(actingUserId || "")}`),
        assets: actingUserId => request(`/assets?actingUserId=${encodeURIComponent(actingUserId || "")}`),
        tickets: filters => {
            const query = new URLSearchParams(Object.entries(filters || {}).filter(([, value]) => value !== null && value !== undefined && value !== ""));
            const serialized = query.toString();
            return request("/tickets" + (serialized ? `?${serialized}` : ""));
        }, comments: actingUserId => request(`/comments?actingUserId=${encodeURIComponent(actingUserId || "")}`),
        technicians: (vendorId, actingUserId) => {
            const query = new URLSearchParams(); if (vendorId) query.set("vendorId", vendorId); if (actingUserId) query.set("actingUserId", actingUserId);
            return request("/technicians" + (query.toString() ? `?${query}` : ""));
        },
        coordinators: (vendorId, actingUserId) => {
            const query = new URLSearchParams(); if (vendorId) query.set("vendorId", vendorId); if (actingUserId) query.set("actingUserId", actingUserId);
            return request("/coordinators" + (query.toString() ? `?${query}` : ""));
        },
        imports: () => request("/imports"), importsPaged: (page, pageSize) => request(`/imports/paged?page=${page}&pageSize=${pageSize}`),
        duplicates: () => request("/duplicates"), audit: () => request("/audit"), onboarding: () => request("/onboarding"),
        create: (resource, payload) => request(`/${resource}`, { method: "POST", body: JSON.stringify(payload) }),
        uploadImport: form => request("/imports", { method: "POST", body: form }),
        updateImport: (id, payload) => request(`/imports/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        commitImport: id => request(`/imports/${id}/commit`, { method: "POST", body: JSON.stringify({}) }),
        updateTicket: (id, payload) => request(`/tickets/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        reopenTicket: (id, actingUserId) => request(`/tickets/${id}/reopen`, { method: "POST", body: JSON.stringify({ actingUserId }) }),
        assignTicket: (id, payload) => request(`/tickets/${id}/assign`, { method: "POST", body: JSON.stringify(payload) }),
        updateTicketStatus: (id, payload) => request(`/tickets/${id}/status`, { method: "POST", body: JSON.stringify(payload) }),
        technicianSuggestions: (id, actingUserId) => request(`/tickets/${id}/technician-suggestions?actingUserId=${encodeURIComponent(actingUserId)}`),
        technicianSchedule: (id, actingUserId) => request(`/technicians/${id}/schedule?actingUserId=${encodeURIComponent(actingUserId)}`),
        updateTechnicianAvailability: (id, payload) => request(`/technicians/${id}/availability`, { method: "PATCH", body: JSON.stringify(payload) }),
        claimTicket: (id, coordinatorId) => request(`/tickets/${id}/claim`, { method: "POST", body: JSON.stringify({ coordinatorId }) }),
        takeoverTicket: (id, coordinatorId, reason) => request(`/tickets/${id}/takeover`, { method: "POST", body: JSON.stringify({ coordinatorId, reason }) }),
        createVendorAdmin: (vendorId, payload) => request(`/vendors/${vendorId}/admins`, { method: "POST", body: JSON.stringify(payload) }),
        addOnboardingItem: (vendorId, payload) => request(`/vendors/${vendorId}/onboarding`, { method: "POST", body: JSON.stringify(payload) }),
        deleteOnboardingItem: (id, actingUserId) => request(`/onboarding/${id}?actingUserId=${encodeURIComponent(actingUserId)}`, { method: "DELETE" }),
        approveOnboardingPhase1: (vendorId, actingUserId) => request(`/vendors/${vendorId}/onboarding/approve-phase1`, { method: "POST", body: JSON.stringify({ actingUserId }) }),
        completeOnboarding: (vendorId, actingUserId) => request(`/vendors/${vendorId}/onboarding/complete`, { method: "POST", body: JSON.stringify({ actingUserId }) }),
        updateVendor: (id, payload) => request(`/vendors/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        updateOnboarding: (id, payload) => request(`/onboarding/${id}`, { method: "PATCH", body: JSON.stringify({ ...payload, actingUserId: payload.actingUserId || Auth.getCurrentUser()?.id }) }),
        addComment: (id, payload) => request(`/tickets/${id}/comments`, { method: "POST", body: JSON.stringify(payload) }),
        decideDuplicate: (id, payload) => request(`/duplicates/${id}/decision`, { method: "POST", body: JSON.stringify(payload) }),
        createTechnician: payload => request("/technicians", { method: "POST", body: JSON.stringify(payload) }),
        createCoordinator: payload => request("/coordinators", { method: "POST", body: JSON.stringify(payload) })
    };
})();
