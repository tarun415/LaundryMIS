// fetch() for the portal's small JSON endpoints (dropdown lists, row details, saves).
// Returns a Promise, so it works the same with .then()/.catch() and with async/await.
// It rejects (instead of silently giving undefined) when the network fails, the request takes
// longer than the timeout, the session has expired (sign-in page instead of JSON) or the server
// returns an error; error.message is then a sentence safe to show the user.
//
//   fetchJson(url).then(list => ...).catch(err => showError(err.message));
//   try { const data = await fetchJson(url); ... } catch (err) { showError(err.message); }
//   fetchJson(url, { method: "POST", json: model })   // sends JSON + the anti-forgery header
//
// jQuery calls use the same sentences through ajaxFailMessage(xhr) / ajaxFail(title).
(function () {
    var timeoutMs = 20000;

    var SESSION_MESSAGE = "Your session may have expired. Please refresh the page and sign in again.";
    var FORBIDDEN_MESSAGE = "You are not allowed to do this, or your session has expired. Please refresh the page and sign in again.";
    var NETWORK_MESSAGE = "Could not reach the server. Check your internet connection and try again.";
    var TIMEOUT_MESSAGE = "The server took too long to answer. Please try again.";

    function fail(message, status) {
        var err = new Error(message);
        err.status = status || 0;
        return Promise.reject(err);
    }

    // The anti-forgery token: the layout sets window.CSRF_TOKEN; pages without the layout
    // (Login, Home, Claim, Register) have it in their form.
    function csrfToken() {
        if (window.CSRF_TOKEN) return window.CSRF_TOKEN;
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : "";
    }

    // GlobalExceptionHandler answers { error, traceId }; anything else gets a general sentence.
    function serverMessage(status, body) {
        var msg = body && body.error ? body.error : "The server could not complete this (error " + status + ").";
        if (body && body.traceId) msg += " Reference: " + body.traceId;
        return msg;
    }

    window.fetchJson = function (url, options) {
        var opts = Object.assign({ credentials: "same-origin" }, options || {});
        var method = (opts.method || "GET").toUpperCase();
        opts.headers = Object.assign({ "Accept": "application/json", "X-Requested-With": "XMLHttpRequest" }, opts.headers || {});

        if (opts.json !== undefined) {
            opts.body = JSON.stringify(opts.json);
            opts.headers["Content-Type"] = "application/json";
            delete opts.json;
        }
        if (method !== "GET" && method !== "HEAD" && !opts.headers["RequestVerificationToken"])
            opts.headers["RequestVerificationToken"] = csrfToken();

        var controller = window.AbortController ? new AbortController() : null;
        var timer = null;
        if (controller && !opts.signal) {
            opts.signal = controller.signal;
            timer = setTimeout(function () { controller.abort(); }, timeoutMs);
        }

        return fetch(url, opts)
            .then(function (res) {
                var type = res.headers.get("Content-Type") || "";
                if (res.status === 401) return fail(SESSION_MESSAGE, res.status);
                if (res.status === 403) return fail(FORBIDDEN_MESSAGE, res.status);
                if (!res.ok) {
                    return (type.indexOf("json") >= 0 ? res.json() : Promise.resolve(null))
                        .catch(function () { return null; })
                        .then(function (body) { return fail(serverMessage(res.status, body), res.status); });
                }
                if (res.status === 204) return null;
                if (type.indexOf("json") < 0)
                    return fail(SESSION_MESSAGE, res.status);   // the sign-in page came back instead of JSON
                return res.json();
            }, function (err) {
                return fail(err && err.name === "AbortError" ? TIMEOUT_MESSAGE : NETWORK_MESSAGE);
            })
            .finally(function () { if (timer) clearTimeout(timer); });
    };

    // Shows a single "Loading…" (or error) placeholder option in a <select> while its list loads.
    window.setSelectMessage = function (select, text) {
        select.innerHTML = "";
        select.appendChild(new Option(text, ""));
    };

    // A dropdown whose list could not load: says so in the dropdown and in a line under it, and
    // loads again (retry) when the user clicks it. selectLoaded() hides the line after a good load.
    function loadNote(select, create) {
        var note = select.parentNode.querySelector('.load-err[data-for="' + select.id + '"]');
        if (!note && create) {
            note = document.createElement("div");
            note.className = "load-err field-err text-danger small mt-1";
            note.setAttribute("role", "alert");
            note.setAttribute("data-for", select.id);
            select.insertAdjacentElement("afterend", note);
        }
        return note;
    }

    window.selectLoadFailed = function (select, message, retry) {
        window.setSelectMessage(select, "Could not load the list (click to try again)");
        var note = loadNote(select, true);
        note.textContent = message;
        note.hidden = false;
        select.disabled = false;
        if (retry) select.addEventListener("focus", retry, { once: true });
    };

    window.selectLoaded = function (select) {
        var note = loadNote(select, false);
        if (note) note.hidden = true;
    };

    // A DataTables detail row filled by a jQuery request: shows "Loading…", then the content, or the
    // error with "click the row again to retry". childRowOpen() tells the click handler whether a
    // click should close the row (it is open with content) or load it (closed, or showing an error).
    //   if (childRowOpen(row, tr)) { row.child.hide(); tr.removeClass('shown'); return; }
    //   loadChildRow(row, tr, function () { return $.get(url); }, format);
    window.childRowOpen = function (row, tr) {
        return row.child.isShown() && !tr.data("loadFailed");
    };

    window.loadChildRow = function (row, tr, request, render) {
        if (tr.data("loading")) return;
        tr.data("loading", true);
        row.child('<div class="text-muted p-2"><i class="fa-solid fa-circle-notch fa-spin"></i> Loading…</div>').show();
        request()
            .done(function (data) {
                tr.data("loadFailed", false);
                row.child(render(data)).show();
                tr.addClass("shown");
            })
            .fail(function (xhr, textStatus) {
                var box = document.createElement("div");
                box.className = "text-danger p-2";
                box.setAttribute("role", "alert");
                box.textContent = window.ajaxFailMessage(xhr, textStatus) + " Click the row again to retry.";
                tr.data("loadFailed", true);
                row.child(box).show();
                tr.removeClass("shown");
            })
            .always(function () { tr.data("loading", false); });
    };

    // The same sentences for a failed jQuery call ($.get / $.post / $.ajax .fail(xhr, textStatus)).
    window.ajaxFailMessage = function (xhr, textStatus) {
        if (textStatus === "timeout") return TIMEOUT_MESSAGE;
        if (!xhr || xhr.status === 0) return NETWORK_MESSAGE;
        if (xhr.status === 401) return SESSION_MESSAGE;
        if (xhr.status === 403) return FORBIDDEN_MESSAGE;
        var body = xhr.responseJSON;
        if (!body && xhr.responseText && (xhr.getResponseHeader("Content-Type") || "").indexOf("json") >= 0) {
            try { body = JSON.parse(xhr.responseText); } catch (e) { body = null; }
        }
        if (xhr.status >= 200 && xhr.status < 300) return SESSION_MESSAGE;   // HTML (sign-in page) instead of JSON
        return serverMessage(xhr.status, body);
    };

    // A ready-made .fail() handler: shows the message in a dialog with the given title.
    //   $.post(url, data).done(...).fail(ajaxFail("Could not save"));
    window.ajaxFail = function (title, after) {
        return function (xhr, textStatus) {
            var msg = window.ajaxFailMessage(xhr, textStatus);
            if (window.LMIS && LMIS.alert) LMIS.alert(title || "Something went wrong", msg, "error");
            else window.alert((title ? title + "\n\n" : "") + msg);
            if (after) after(msg);
        };
    };
})();
