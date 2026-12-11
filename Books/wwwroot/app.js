const statuses = [
    { id: "reading", label: "Reading" },
    { id: "to-read", label: "To Read" },
    { id: "want", label: "Want" },
    { id: "done", label: "Done" }
];

const app = document.getElementById("app");
const statusNode = document.getElementById("status");
const sheet = document.getElementById("sheet");
const form = document.getElementById("book-form");
const heading = document.getElementById("book-heading");
const titleInput = document.getElementById("book-title");
const authorInput = document.getElementById("book-author");
const statusInput = document.getElementById("book-status");
const pagesInput = document.getElementById("book-pages");
const pageInput = document.getElementById("book-page");
const saveButton = document.getElementById("book-save");
const deleteButton = document.getElementById("book-delete");
const formError = document.getElementById("form-error");

let shelf = { books: [] };
let filter = currentFilter();
let editing = null;
let deleteArmed = false;
let queue = Promise.resolve();
let latest = 0;
let holdRender = false;

window.addEventListener("hashchange", () => {
    filter = currentFilter();
    render();
});

app.addEventListener("click", (event) => {
    const chip = event.target.closest("[data-filter]");
    if (chip) {
        filter = chip.dataset.filter;
        const url = filter === "all" ? location.pathname + location.search : "#" + filter;
        history.replaceState(null, "", url);
        render();
        return;
    }

    if (event.target.closest("[data-add]")) {
        openAdd();
        return;
    }

    const edit = event.target.closest("[data-edit]");
    if (edit) {
        openEdit(edit.closest("[data-id]").dataset.id);
        return;
    }

    const step = event.target.closest("[data-step]");
    if (step) {
        const card = step.closest("[data-id]");
        const book = find(card.dataset.id);
        if (!book || book.pages <= 0) return;
        const input = card.querySelector("[data-page]");
        const current = input ? Number(input.value) : book.page;
        const next = clampPage((Number.isFinite(current) ? current : book.page) + Number(step.dataset.step), book.pages);
        rememberPage(book, next);
        render();
        send("/api/books/" + book.id + "/page", { body: { page: next } });
    }
});

app.addEventListener("input", (event) => {
    const input = event.target.closest("[data-page]");
    if (!input || input.value === "") return;
    const card = input.closest("[data-id]");
    const book = find(card.dataset.id);
    if (!book || book.pages <= 0) return;
    const page = clampPage(input.value, book.pages);
    const percent = pagePercent(page, book.pages);
    const label = card.querySelector(".pct");
    const bar = card.querySelector(".meter > span");
    if (label && percent != null) label.textContent = percent + "%";
    if (bar && percent != null) bar.style.width = percent + "%";
});

app.addEventListener("change", (event) => {
    const input = event.target.closest("[data-page]");
    if (!input) return;
    const book = find(input.closest("[data-id]").dataset.id);
    if (!book) return;
    const page = clampPage(input.value === "" ? 0 : input.value, book.pages);
    input.value = String(page);
    rememberPage(book, page);
    send("/api/books/" + book.id + "/page", { body: { page } });
});

app.addEventListener("focusin", (event) => {
    if (event.target.matches("[data-page]")) holdRender = true;
});

app.addEventListener("focusout", (event) => {
    if (!event.target.matches("[data-page]")) return;
    holdRender = false;
    const next = event.relatedTarget;
    if (next && app.contains(next)) return;
    render();
});

app.addEventListener("keydown", (event) => {
    if (event.key !== "Enter") return;
    const input = event.target.closest("[data-page]");
    if (!input) return;
    event.preventDefault();
    input.blur();
});

app.addEventListener("wheel", (event) => {
    if (event.target.matches && event.target.matches("input[type=number]")) event.target.blur();
}, { passive: true });

form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const body = {
        title: titleInput.value,
        author: authorInput.value,
        status: statusInput.value,
        pages: pagesInput.value === "" ? 0 : Number(pagesInput.value),
        page: pageInput.value === "" ? 0 : Number(pageInput.value)
    };
    try {
        showError("");
        if (editing) await send("/api/books/" + editing, { method: "PUT", body });
        else await send("/api/books", { body });
        sheet.close();
    } catch (error) {
        showError(error.message);
    }
});

deleteButton.addEventListener("click", async () => {
    if (!editing) return;
    if (!deleteArmed) {
        deleteArmed = true;
        deleteButton.textContent = "Remove this book?";
        return;
    }
    try {
        showError("");
        await send("/api/books/" + editing, { method: "DELETE" });
        sheet.close();
    } catch (error) {
        showError(error.message);
    }
});

statusInput.addEventListener("change", () => {
    if (statusInput.value !== "done") return;
    const pages = Number(pagesInput.value);
    if (Number.isFinite(pages) && pages > 0) pageInput.value = String(pages);
});

pagesInput.addEventListener("input", () => {
    const pages = Number(pagesInput.value);
    if (Number.isFinite(pages) && pages > 0) pageInput.max = String(pages);
    else pageInput.removeAttribute("max");
});

sheet.addEventListener("click", (event) => {
    if (event.target === sheet) sheet.close();
});

sheet.addEventListener("close", () => {
    deleteArmed = false;
    deleteButton.textContent = "Remove";
    formError.hidden = true;
});

document.querySelector("[data-close]").addEventListener("click", () => sheet.close());

function currentFilter() {
    const hash = location.hash.replace("#", "");
    return hash === "all" || statuses.some((item) => item.id === hash) ? hash : "all";
}

function find(id) {
    return shelf.books.find((book) => book.id === id);
}

function labelFor(status) {
    const match = statuses.find((item) => item.id === status);
    return match ? match.label : status;
}

function pagePercent(page, pages) {
    if (!pages || pages <= 0) return null;
    page = Math.max(0, Math.min(pages, page));
    if (page <= 0) return 0;
    if (page >= pages) return 100;
    const value = Math.round((page * 100) / pages);
    return value > 99 ? 99 : value;
}

function clampPage(value, pages) {
    const number = Number(value);
    if (!Number.isFinite(number)) return 0;
    return Math.min(pages, Math.max(0, Math.round(number)));
}

function rememberPage(book, page) {
    page = clampPage(page, book.pages);
    book.page = page;
    book.percent = pagePercent(page, book.pages);
    if (book.status === "done" && book.pages > 0 && page < book.pages) {
        book.status = "reading";
        book.statusLabel = "Reading";
    }
    return page;
}

function esc(value) {
    return String(value ?? "").replace(/[&<>"']/g, (ch) => ({
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        "\"": "&quot;",
        "'": "&#39;"
    }[ch]));
}

function render() {
    if (holdRender) return;
    const y = window.scrollY;
    app.innerHTML = markup();
    window.scrollTo(0, y);
    refreshStatus();
}

function markup() {
    const books = shelf.books || [];
    let html = '<div class="library">';
    html += '<div class="toolbar"><button class="primary" type="button" data-add>Add a book</button></div>';
    html += chips();
    if (books.length === 0) {
        html += empty("The shelf is empty.", "Add a book, then keep the page you are on.");
    } else {
        const groups = filter === "all" ? statuses.map((item) => item.id) : [filter];
        let any = false;
        for (const status of groups) {
            const group = books.filter((book) => book.status === status);
            if (group.length === 0) continue;
            any = true;
            html += `<section class="group ${esc(status)}">`;
            html += `<div class="group-head"><h2>${esc(labelFor(status))}</h2><span class="group-count">${group.length}</span></div>`;
            for (const book of group) html += card(book);
            html += "</section>";
        }
        if (!any) html += empty("Nothing in " + labelFor(filter) + ".", "Books you move here will show up in this list.");
    }
    html += "</div>";
    return html;
}

function chips() {
    const books = shelf.books || [];
    let html = '<div class="chips" role="tablist" aria-label="Status">';
    const allCount = books.length;
    html += chip("all", "All", allCount, filter === "all");
    for (const status of statuses) {
        const count = books.filter((book) => book.status === status.id).length;
        html += chip(status.id, status.label, count, filter === status.id);
    }
    html += "</div>";
    return html;
}

function chip(id, label, count, active) {
    return `<button class="chip${active ? " active" : ""}" type="button" role="tab" aria-selected="${active ? "true" : "false"}" data-filter="${esc(id)}">${esc(label)} ${count}</button>`;
}

function empty(title, copy) {
    return `<div class="empty-state"><p>${esc(title)}</p><p class="empty-copy">${esc(copy)}</p></div>`;
}

function card(book) {
    const done = book.status === "done" ? " is-done" : "";
    let html = `<article class="book${done}" data-id="${esc(book.id)}">`;
    html += '<div class="book-top"><div>';
    html += `<h3 class="book-title"><button type="button" data-edit>${esc(book.title)}</button></h3>`;
    if (book.author) html += `<p class="author">${esc(book.author)}</p>`;
    html += '</div><div class="book-side">';
    html += `<span class="pill ${esc(book.status)}">${esc(book.statusLabel || labelFor(book.status))}</span>`;
    html += '<button class="text-btn" type="button" data-edit>Edit</button>';
    html += "</div></div>";
    if (book.pages > 0) {
        const percent = book.percent == null ? 0 : book.percent;
        html += `<div class="meter" role="img" aria-label="${percent} percent"><span style="width:${percent}%"></span></div>`;
        html += '<div class="page-row">';
        html += `<button class="step" type="button" data-step="-1"${book.page <= 0 ? " disabled" : ""} aria-label="Previous page">−</button>`;
        html += `<label><span class="sr">Page for ${esc(book.title)}</span><input data-page type="number" inputmode="numeric" min="0" max="${book.pages}" value="${book.page}" /></label>`;
        html += `<span class="of">of ${book.pages}</span>`;
        html += `<button class="step" type="button" data-step="1"${book.page >= book.pages ? " disabled" : ""} aria-label="Next page">+</button>`;
        html += `<strong class="pct">${percent}%</strong>`;
        html += "</div>";
    } else {
        html += '<p class="missing-pages"><button class="text-btn" type="button" data-edit>Add a page count</button></p>';
    }
    html += "</article>";
    return html;
}

function openAdd() {
    editing = null;
    deleteArmed = false;
    form.reset();
    heading.textContent = "Add a book";
    saveButton.textContent = "Add";
    deleteButton.hidden = true;
    deleteButton.textContent = "Remove";
    statusInput.value = "to-read";
    pageInput.removeAttribute("max");
    showError("");
    sheet.showModal();
    titleInput.focus();
}

function openEdit(id) {
    const book = find(id);
    if (!book) return;
    editing = id;
    deleteArmed = false;
    heading.textContent = "Edit book";
    saveButton.textContent = "Save";
    deleteButton.hidden = false;
    deleteButton.textContent = "Remove";
    titleInput.value = book.title;
    authorInput.value = book.author || "";
    statusInput.value = book.status;
    pagesInput.value = book.pages > 0 ? String(book.pages) : "";
    pageInput.value = book.pages > 0 || book.page > 0 ? String(book.page) : "";
    if (book.pages > 0) pageInput.max = String(book.pages);
    else pageInput.removeAttribute("max");
    showError("");
    sheet.showModal();
    titleInput.focus();
}

function showError(message) {
    formError.hidden = !message;
    formError.textContent = message || "";
}

function refreshStatus(message, isError) {
    statusNode.classList.toggle("is-error", !!isError);
    if (message) {
        statusNode.textContent = message;
        return;
    }
    const books = shelf.books || [];
    const reading = books.filter((book) => book.status === "reading").length;
    if (reading > 0) statusNode.textContent = reading === 1 ? "1 reading" : reading + " reading";
    else statusNode.textContent = books.length === 1 ? "1 book" : books.length + " books";
}

function send(url, options) {
    const mine = ++latest;
    const run = queue.then(() => sendNow(url, options || {}, mine));
    queue = run.then(() => {}, () => {});
    return run;
}

async function sendNow(url, options, mine) {
    refreshStatus("Saving…");
    const response = await fetch(url, {
        method: options.method || "POST",
        headers: { "Content-Type": "application/json", "Accept": "application/json" },
        body: options.body == null ? undefined : JSON.stringify(options.body)
    });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) {
        refreshStatus(data.error || "Could not save.", true);
        throw new Error(data.error || "Could not save.");
    }
    if (mine === latest) {
        shelf = data;
        render();
        refreshStatus();
    }
    return data;
}

fetch("/api/books", { headers: { Accept: "application/json" } })
    .then(async (response) => {
        const data = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(data.error || "Could not load the shelf.");
        shelf = data;
        render();
    })
    .catch((error) => {
        app.innerHTML = `<div class="library"><p class="form-error">${esc(error.message || "Could not load the shelf.")}</p></div>`;
        refreshStatus(error.message || "Could not load the shelf.", true);
    });
