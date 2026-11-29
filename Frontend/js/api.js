/* HVAC Connect API client. Configure window.HVAC_API_URL before this file when hosted separately. */
(() => {
    const base = (window.HVAC_API_URL || "http://localhost:5000/api").replace(/\/$/, "");
    const request = async (path, options = {}) => {
        const response = await fetch(`${base}${path}`, {
            ...options,
            headers: { ...(options.body instanceof FormData ? {} : { "Content-Type": "application/json" }), ...(options.headers || {}) }
        });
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
        signup: (name, email, password) => request("/auth/signup", { method: "POST", body: JSON.stringify({ name, email, password }) }),
        me: id => request(`/auth/me/${id}`),
        dashboard: () => request("/dashboard/summary"),
        vendors: () => request("/vendors"), customers: () => request("/customers"), brandAccounts: () => request("/brand-accounts"),
        locations: () => request("/locations"), assets: () => request("/assets"),
        tickets: filters => {
            const query = new URLSearchParams(Object.entries(filters || {}).filter(([, value]) => value !== null && value !== undefined && value !== ""));
            const serialized = query.toString();
            return request("/tickets" + (serialized ? `?${serialized}` : ""));
        }, comments: () => request("/comments"),
        technicians: vendorId => request("/technicians" + (vendorId ? `?vendorId=${encodeURIComponent(vendorId)}` : "")),
        coordinators: vendorId => request("/coordinators" + (vendorId ? `?vendorId=${encodeURIComponent(vendorId)}` : "")),
        imports: () => request("/imports"), duplicates: () => request("/duplicates"), audit: () => request("/audit"), onboarding: () => request("/onboarding"),
        create: (resource, payload) => request(`/${resource}`, { method: "POST", body: JSON.stringify(payload) }),
        uploadImport: form => request("/imports", { method: "POST", body: form }),
        updateImport: (id, payload) => request(`/imports/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        commitImport: id => request(`/imports/${id}/commit`, { method: "POST", body: JSON.stringify({}) }),
        updateTicket: (id, payload) => request(`/tickets/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        claimTicket: (id, coordinatorId) => request(`/tickets/${id}/claim`, { method: "POST", body: JSON.stringify({ coordinatorId }) }),
        takeoverTicket: (id, coordinatorId, reason) => request(`/tickets/${id}/takeover`, { method: "POST", body: JSON.stringify({ coordinatorId, reason }) }),
        updateVendor: (id, payload) => request(`/vendors/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        updateOnboarding: (id, payload) => request(`/onboarding/${id}`, { method: "PATCH", body: JSON.stringify(payload) }),
        addComment: (id, payload) => request(`/tickets/${id}/comments`, { method: "POST", body: JSON.stringify(payload) }),
        decideDuplicate: (id, payload) => request(`/duplicates/${id}/decision`, { method: "POST", body: JSON.stringify(payload) }),
        createTechnician: payload => request("/technicians", { method: "POST", body: JSON.stringify(payload) }),
        createCoordinator: payload => request("/coordinators", { method: "POST", body: JSON.stringify(payload) })
    };
})();
