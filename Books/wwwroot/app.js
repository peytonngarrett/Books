const statuses = [
    { id: "reading", label: "Reading" },
    { id: "to-read", label: "To Read" },
    { id: "want", label: "Want" },
    { id: "done", label: "Done" }
];

const sections = [
    { id: "shelf", label: "Shelf" },
    { id: "progress", label: "Progress" },
    { id: "viewer", label: "Shelf Viewer" },
    { id: "study", label: "Self Study" },
    { id: "bible", label: "Bible" },
    { id: "sessions", label: "Sessions" },
    { id: "vocab", label: "Vocab Builder" },
    { id: "upload", label: "Upload" }
];

const ranges = [
    { id: "today", label: "Today" },
    { id: "week", label: "This week" },
    { id: "month", label: "This month" },
    { id: "30", label: "30 days" },
    { id: "year", label: "This year" },
    { id: "all", label: "All" },
    { id: "custom", label: "Custom" }
];

const spineColors = ["#6e3b3b", "#3e4f6e", "#245c4a", "#6b4a2a", "#4a3f6b", "#1f4e5f", "#7a3e4a", "#3f5344", "#5c4033", "#243044"];

const app = document.getElementById("app");
const tabs = document.getElementById("tabs");
const statusNode = document.getElementById("status");
const sheet = document.getElementById("sheet");
const form = document.getElementById("book-form");
const heading = document.getElementById("book-heading");
const titleInput = document.getElementById("book-title");
const authorInput = document.getElementById("book-author");
const statusInput = document.getElementById("book-status");
const pagesInput = document.getElementById("book-pages");
const pageInput = document.getElementById("book-page");
const caseInput = document.getElementById("book-case");
const shelfInput = document.getElementById("book-shelf");
const positionInput = document.getElementById("book-position");
const ereaderInput = document.getElementById("book-ereader");
const topicInput = document.getElementById("book-topic");
const saveButton = document.getElementById("book-save");
const deleteButton = document.getElementById("book-delete");
const formError = document.getElementById("form-error");
const topicSheet = document.getElementById("topic-sheet");
const topicForm = document.getElementById("topic-form");
const topicHeading = document.getElementById("topic-heading");
const topicNameInput = document.getElementById("topic-name");
const goalRows = document.getElementById("goal-rows");
const topicBooks = document.getElementById("topic-books");
const topicSave = document.getElementById("topic-save");
const topicDelete = document.getElementById("topic-delete");
const topicError = document.getElementById("topic-error");

let shelf = { books: [], topics: [] };
let editing = null;
let editingTopic = null;
let deleteArmed = false;
let topicDeleteArmed = false;
let queue = Promise.resolve();
let latest = 0;
let holdRender = false;
let keepScroll = true;
let rangeKey = "month";
let customFrom = "";
let customTo = "";
let stats = null;
let statsKey = "";
let statsError = "";
let statsFlight = "";
let statsToken = 0;
let studyStats = null;
let studyKey = "";
let studyError = "";
let studyFlight = "";
let studyToken = 0;
let promptText = "";
let csvDraft = "";
let importNote = "";
let importError = "";
let importErrors = [];
let bible = null;
let bibleError = "";
let biblePane = "overview";
let bibleTestament = "all";
let bibleProgressView = "table";
try {
    const savedBibleView = localStorage.getItem("books-bible-progress");
    if (savedBibleView === "cards" || savedBibleView === "table") bibleProgressView = savedBibleView;
} catch {
    bibleProgressView = "table";
}
let bibleFlight = false;
let bibleToken = 0;
let vocab = null;
let vocabDay = "";
let vocabError = "";
let vocabFlight = false;
let vocabDraft = { word: "", meaning: "", confidence: "1" };
let vocabFormError = "";
let vocabRemove = "";
let sessions = null;
let sessionsError = "";
let sessionsFlight = false;
let sessionsToken = 0;
let sessionDraft = emptySessionDraft();
let sessionFormError = "";
let sessionRemove = "";
const layoutToggle = document.getElementById("layout-toggle");
let layoutExpanded = true;
let layoutWide = window.innerWidth >= 800;
try {
    const savedLayout = localStorage.getItem("books-layout");
    if (savedLayout === "compact") layoutExpanded = false;
    else if (savedLayout === "expand") layoutExpanded = true;
} catch {
    layoutExpanded = true;
}

window.addEventListener("hashchange", () => {
    keepScroll = false;
    render();
});

window.addEventListener("resize", () => {
    const wide = window.innerWidth >= 800;
    if (wide === layoutWide) return;
    layoutWide = wide;
    render();
});

if (layoutToggle) {
    layoutToggle.addEventListener("click", (event) => {
        const button = event.target.closest("[data-layout]");
        if (!button) return;
        const next = button.dataset.layout === "expand";
        if (next === layoutExpanded) return;
        layoutExpanded = next;
        try {
            localStorage.setItem("books-layout", next ? "expand" : "compact");
        } catch {
            // The choice still applies until the page is reloaded.
        }
        render();
        layoutToggle.querySelector('[data-layout="' + button.dataset.layout + '"]')?.focus();
    });
}

function useExpanded() {
    return layoutExpanded && window.innerWidth >= 800;
}

function libraryOpen(extra) {
    const bits = ["library"];
    if (extra) bits.push(extra);
    if (useExpanded()) bits.push("is-expanded");
    return '<div class="' + bits.join(" ") + '">';
}

function syncLayoutToggle() {
    if (!layoutToggle) return;
    layoutToggle.hidden = window.innerWidth < 800;
    for (const button of layoutToggle.querySelectorAll("[data-layout]")) {
        const on = (button.dataset.layout === "expand") === layoutExpanded;
        button.setAttribute("aria-pressed", on ? "true" : "false");
    }
}

tabs.addEventListener("click", (event) => {
    const tab = event.target.closest("[data-section]");
    if (!tab) return;
    go(tab.dataset.section);
});

app.addEventListener("click", (event) => {
    const sectionTab = event.target.closest("[data-section]");
    if (sectionTab) {
        go(sectionTab.dataset.section);
        return;
    }

    const chip = event.target.closest("[data-filter]");
    if (chip) {
        go(chip.dataset.filter === "all" ? "shelf" : chip.dataset.filter);
        return;
    }

    const range = event.target.closest("[data-range]");
    if (range) {
        rangeKey = range.dataset.range;
        if (rangeKey === "custom" && !customFrom) {
            const today = startOfDay(new Date());
            customFrom = ymd(addDays(today, -6));
            customTo = ymd(today);
        }
        stats = null;
        statsKey = "";
        statsError = "";
        render();
        return;
    }

    if (event.target.closest("[data-retry-sessions]")) {
        sessions = null;
        sessionsError = "";
        refreshSessions();
        return;
    }

    if (event.target.closest("[data-add]")) {
        openAdd();
        return;
    }

    if (event.target.closest("[data-add-topic]")) {
        openTopic(null);
        return;
    }

    const topicEdit = event.target.closest("[data-topic]");
    if (topicEdit) {
        openTopic(topicEdit.dataset.topic);
        return;
    }

    if (event.target.closest("[data-import]")) {
        runImport();
        return;
    }

    const sessionDelete = event.target.closest("[data-session-remove]");
    if (sessionDelete) {
        removeSession(sessionDelete.dataset.sessionRemove);
        return;
    }

    if (event.target.closest("[data-copy-prompt]")) {
        copyPrompt();
        return;
    }

    if (event.target.closest("[data-retry-stats]")) {
        stats = null;
        statsKey = "";
        statsError = "";
        render();
        return;
    }

    if (event.target.closest("[data-retry-bible]")) {
        bible = null;
        bibleError = "";
        render();
        return;
    }

    const biblePaneButton = event.target.closest("[data-bible-pane]");
    if (biblePaneButton) {
        biblePane = biblePaneButton.dataset.biblePane;
        render();
        return;
    }

    const bibleTestamentButton = event.target.closest("[data-bible-testament]");
    if (bibleTestamentButton) {
        bibleTestament = bibleTestamentButton.dataset.bibleTestament;
        render();
        return;
    }

    const bibleViewButton = event.target.closest("[data-bible-view]");
    if (bibleViewButton) {
        const next = bibleViewButton.dataset.bibleView === "cards" ? "cards" : "table";
        if (next === bibleProgressView) return;
        bibleProgressView = next;
        try {
            localStorage.setItem("books-bible-progress", next);
        } catch {
            // The choice still applies until the page is reloaded.
        }
        render();
        return;
    }

    const bibleStep = event.target.closest("[data-bible-step]");
    if (bibleStep) {
        const card = bibleStep.closest("[data-bible]");
        const book = bibleBook(card && card.dataset.bible);
        if (!book) return;
        const input = card.querySelector("[data-bible-current]");
        const typed = input && input.value !== "" ? Number(input.value) : book.current;
        const next = clampCount(Number.isFinite(typed) ? typed : book.current, book.chapters) + Number(bibleStep.dataset.bibleStep);
        commitBibleBook(book, { current: next });
        return;
    }

    const vocabSearchLink = event.target.closest("[data-vocab-search]");
    if (vocabSearchLink) {
        const card = vocabSearchLink.closest("[data-vocab]");
        const input = card && card.querySelector("[data-vocab-word]");
        const typed = input ? input.value.trim().replace(/\s+/g, " ") : "";
        const entry = vocabEntry(card && card.dataset.vocab);
        const word = typed || (entry && entry.word) || "";
        if (word) vocabSearchLink.href = vocabSearch(word);
    }

    const vocabLevel = event.target.closest("[data-vocab-level]");
    if (vocabLevel) {
        const card = vocabLevel.closest("[data-vocab]");
        const entry = vocabEntry(card && card.dataset.vocab);
        if (!entry) return;
        const confidence = Number(vocabLevel.dataset.vocabLevel);
        if (entry.confidence === confidence) return;
        commitVocab(entry.id, { confidence });
        return;
    }

    if (event.target.closest("[data-vocab-next]")) {
        if (!vocabFlight) drawVocab(true);
        return;
    }

    if (event.target.closest("[data-vocab-retry]")) {
        vocab = null;
        vocabDay = "";
        vocabError = "";
        render();
        return;
    }

    const vocabRemoveButton = event.target.closest("[data-vocab-remove]");
    if (vocabRemoveButton) {
        const card = vocabRemoveButton.closest("[data-vocab]");
        const id = card && card.dataset.vocab;
        if (!id) return;
        if (vocabRemove !== id) {
            vocabRemove = id;
            render();
            return;
        }
        removeVocab(id);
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
    if (event.target.id === "vocab-word" || event.target.id === "vocab-meaning" || event.target.id === "vocab-confidence") {
        if (event.target.id === "vocab-word") vocabDraft.word = event.target.value;
        if (event.target.id === "vocab-meaning") vocabDraft.meaning = event.target.value;
        if (event.target.id === "vocab-confidence") vocabDraft.confidence = event.target.value;
        return;
    }

    if (event.target.id === "csv-text") {
        csvDraft = event.target.value;
        return;
    }

    const bibleCurrent = event.target.closest("[data-bible-current]");
    if (bibleCurrent && bibleCurrent.value !== "") {
        const card = bibleCurrent.closest("[data-bible]");
        const book = bibleBook(card && card.dataset.bible);
        if (book) {
            const current = clampCount(bibleCurrent.value, book.chapters);
            const percent = roundAway(current * 100 / book.chapters);
            const label = card.querySelector(".pct");
            const bar = card.querySelector(".meter > span");
            if (label) label.textContent = percent + "%";
            if (bar) bar.style.width = Math.min(percent, 100) + "%";
        }
    }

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
    const vocabField = event.target.closest("[data-vocab-field]");
    if (vocabField) {
        const card = vocabField.closest("[data-vocab]");
        const entry = vocabEntry(card && card.dataset.vocab);
        if (!entry) return;
        const patch = {};
        if (vocabField.hasAttribute("data-vocab-word")) patch.word = vocabField.value;
        if (vocabField.hasAttribute("data-vocab-meaning")) patch.meaning = vocabField.value;
        if (vocabField.hasAttribute("data-vocab-added")) patch.added = vocabField.value;
        if (vocabField.hasAttribute("data-vocab-appeared")) patch.appeared = vocabField.value;
        if (vocabField.hasAttribute("data-vocab-confidence")) patch.confidence = Number(vocabField.value);
        commitVocab(entry.id, patch, false);
        return;
    }

    if (event.target.id === "csv-file") {
        const chosen = event.target.files && event.target.files[0];
        if (!chosen) return;
        if (chosen.size > 1500000) {
            importError = "Keep the CSV under 1.5 MB.";
            importNote = "";
            render();
            return;
        }
        const reader = new FileReader();
        reader.onload = () => {
            csvDraft = String(reader.result || "");
            importNote = "";
            importError = "";
            importErrors = [];
            render();
        };
        reader.readAsText(chosen);
        return;
    }

    if (event.target.id === "bible-start" || event.target.id === "bible-pace") {
        commitBibleSettings();
        return;
    }

    if (event.target.matches("[data-bible-notes], [data-bible-study]")) {
        const card = event.target.closest("[data-bible]");
        const book = bibleBook(card && card.dataset.bible);
        if (!book) return;
        commitBibleBook(book, event.target.matches("[data-bible-notes]")
            ? { notes: event.target.checked }
            : { study: event.target.checked });
        return;
    }

    const bibleField = event.target.closest("[data-bible-current], [data-bible-starting], [data-bible-reads]");
    if (bibleField) {
        const card = bibleField.closest("[data-bible]");
        const book = bibleBook(card && card.dataset.bible);
        if (!book) return;
        const patch = {};
        const value = bibleField.value === "" ? 0 : Number(bibleField.value);
        if (bibleField.hasAttribute("data-bible-current")) patch.current = value;
        if (bibleField.hasAttribute("data-bible-starting")) patch.starting = value;
        if (bibleField.hasAttribute("data-bible-reads")) patch.reads = value;
        commitBibleBook(book, patch, false);
        const saved = bibleField.hasAttribute("data-bible-reads") ? book.reads : bibleField.hasAttribute("data-bible-starting") ? book.starting : book.current;
        bibleField.value = String(saved);
        return;
    }

    if (event.target.id === "custom-from" || event.target.id === "custom-to") {
        if (event.target.id === "custom-from") customFrom = event.target.value;
        else customTo = event.target.value;
        stats = null;
        statsKey = "";
        statsError = "";
        render();
        return;
    }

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
    if (editingField(event.target)) holdRender = true;
});

app.addEventListener("focusout", (event) => {
    if (!editingField(event.target)) return;
    holdRender = false;
    const next = event.relatedTarget;
    if (next && app.contains(next)) return;
    render();
});

app.addEventListener("keydown", (event) => {
    if (event.key !== "Enter") return;
    if (event.target.closest("#vocab-add")) return;
    const input = event.target.closest("[data-page], [data-bible-field], [data-vocab-field]");
    if (!input) return;
    event.preventDefault();
    input.blur();
});

function editingField(target) {
    return target.matches("[data-page], [data-bible-field], [data-vocab-field], #vocab-word, #vocab-meaning, #vocab-confidence");
}

document.addEventListener("wheel", (event) => {
    if (event.target.matches && event.target.matches("input[type=number]")) event.target.blur();
}, { passive: true });

form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const onReader = ereaderInput.checked;
    const body = {
        title: titleInput.value,
        author: authorInput.value,
        status: statusInput.value,
        pages: pagesInput.value === "" ? 0 : Number(pagesInput.value),
        page: pageInput.value === "" ? 0 : Number(pageInput.value),
        bookcase: onReader ? "" : caseInput.value,
        shelf: onReader ? 0 : Number(shelfInput.value || 0),
        position: onReader ? 0 : Number(positionInput.value || 0),
        eReader: onReader,
        topicId: topicInput.value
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

ereaderInput.addEventListener("change", syncPlaceFields);
caseInput.addEventListener("input", syncPlaceFields);

sheet.addEventListener("click", (event) => {
    if (event.target === sheet) sheet.close();
});

sheet.addEventListener("close", () => {
    deleteArmed = false;
    deleteButton.textContent = "Remove";
    formError.hidden = true;
});

document.querySelector("[data-close]").addEventListener("click", () => sheet.close());

topicForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    let goals;
    try {
        goals = goalPayload();
    } catch (error) {
        showTopicError(error.message);
        return;
    }
    const body = {
        name: topicNameInput.value,
        goals,
        bookIds: [...topicBooks.querySelectorAll("[data-topic-book]:checked")].map((input) => input.value)
    };
    try {
        showTopicError("");
        if (editingTopic) await send("/api/topics/" + editingTopic, { method: "PUT", body });
        else await send("/api/topics", { body });
        topicSheet.close();
    } catch (error) {
        showTopicError(error.message);
    }
});

topicDelete.addEventListener("click", async () => {
    if (!editingTopic) return;
    if (!topicDeleteArmed) {
        topicDeleteArmed = true;
        topicDelete.textContent = "Remove this topic?";
        return;
    }
    try {
        showTopicError("");
        await send("/api/topics/" + editingTopic, { method: "DELETE" });
        topicSheet.close();
    } catch (error) {
        showTopicError(error.message);
    }
});

document.getElementById("add-goal").addEventListener("click", () => {
    goalRows.appendChild(goalRow({ period: "week" }));
});

goalRows.addEventListener("click", (event) => {
    const button = event.target.closest("[data-remove-goal]");
    if (!button) return;
    button.closest(".goal-row").remove();
});

topicSheet.addEventListener("click", (event) => {
    if (event.target === topicSheet) topicSheet.close();
});

topicSheet.addEventListener("close", () => {
    topicDeleteArmed = false;
    topicDelete.textContent = "Remove";
    topicError.hidden = true;
});

document.querySelector("[data-close-topic]").addEventListener("click", () => topicSheet.close());

app.addEventListener("submit", (event) => {
    if (event.target.id === "session-add") {
        event.preventDefault();
        addSession();
        return;
    }
    if (event.target.id !== "vocab-add") return;
    event.preventDefault();
    addVocabWord();
});

app.addEventListener("change", (event) => {
    if (event.target.id !== "session-kind") return;
    sessionDraft = readSessionDraft();
    sessionDraft.kind = event.target.value === "bible" ? "bible" : "book";
    render();
});

function section() {
    const hash = location.hash.replace("#", "");
    if (hash === "progress" || hash === "viewer" || hash === "study" || hash === "bible" || hash === "sessions" || hash === "vocab" || hash === "upload") return hash;
    return "shelf";
}

function currentFilter() {
    const hash = location.hash.replace("#", "");
    if (hash === "all" || hash === "shelf" || hash === "") return "all";
    return statuses.some((item) => item.id === hash) ? hash : "all";
}

function go(hash) {
    const next = hash && hash !== "shelf" ? "#" + hash : location.pathname + location.search;
    const same = hash && hash !== "shelf" ? location.hash === "#" + hash : !location.hash || location.hash === "#shelf";
    keepScroll = same;
    history.replaceState(null, "", next);
    render();
}

function find(id) {
    return (shelf.books || []).find((book) => book.id === id);
}

function findTopic(id) {
    return (shelf.topics || []).find((topic) => topic.id === id);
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

function num(value) {
    return Number(value || 0).toLocaleString();
}

function startOfDay(date) {
    return new Date(date.getFullYear(), date.getMonth(), date.getDate());
}

function addDays(date, days) {
    const next = new Date(date);
    next.setDate(next.getDate() + days);
    return next;
}

function ymd(date) {
    const pad = (n) => String(n).padStart(2, "0");
    return date.getFullYear() + "-" + pad(date.getMonth() + 1) + "-" + pad(date.getDate());
}

function parseYmd(value) {
    const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value || "");
    if (!match) return null;
    const date = new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
    if (ymd(date) !== value) return null;
    return date;
}

function iso(date) {
    const pad = (n) => String(Math.abs(Math.trunc(n))).padStart(2, "0");
    const off = -date.getTimezoneOffset();
    const sign = off >= 0 ? "+" : "-";
    const abs = Math.abs(off);
    return date.getFullYear() + "-" + pad(date.getMonth() + 1) + "-" + pad(date.getDate())
        + "T" + pad(date.getHours()) + ":" + pad(date.getMinutes()) + ":" + pad(date.getSeconds())
        + sign + pad(Math.floor(abs / 60)) + ":" + pad(abs % 60);
}

function timeZone() {
    try {
        return Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";
    } catch {
        return "UTC";
    }
}

function bounds() {
    const today = startOfDay(new Date());
    if (rangeKey === "today") return [today, addDays(today, 1)];
    if (rangeKey === "week") {
        const start = addDays(today, -((today.getDay() + 6) % 7));
        return [start, addDays(start, 7)];
    }
    if (rangeKey === "month") return [new Date(today.getFullYear(), today.getMonth(), 1), new Date(today.getFullYear(), today.getMonth() + 1, 1)];
    if (rangeKey === "30") return [addDays(today, -29), addDays(today, 1)];
    if (rangeKey === "year") return [new Date(today.getFullYear(), 0, 1), new Date(today.getFullYear() + 1, 0, 1)];
    if (rangeKey === "all") return [new Date(2000, 0, 1), addDays(today, 1)];
    let from = parseYmd(customFrom) || addDays(today, -6);
    let to = parseYmd(customTo) || today;
    if (from > to) {
        const swap = from;
        from = to;
        to = swap;
    }
    return [from, addDays(to, 1)];
}

function rangeText(from, toExclusive) {
    const last = new Date(toExclusive.getTime() - 1);
    const sameDay = ymd(from) === ymd(last);
    const startText = from.toLocaleDateString(undefined, { month: "short", day: "numeric", year: from.getFullYear() === last.getFullYear() && !sameDay ? undefined : "numeric" });
    if (sameDay) return from.toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });
    const endText = last.toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });
    return startText + " – " + endText;
}

function render() {
    if (holdRender) return;
    const y = keepScroll ? window.scrollY : 0;
    keepScroll = true;
    tabs.innerHTML = sections.map((item) => {
        const on = item.id === section();
        return `<button class="tab${on ? " active" : ""}" type="button" data-section="${item.id}" aria-selected="${on ? "true" : "false"}">${esc(item.label)}</button>`;
    }).join("");
    syncLayoutToggle();
    app.innerHTML = markup();
    const box = document.getElementById("csv-text");
    if (box) box.value = csvDraft;
    const prompt = document.getElementById("prompt-text");
    if (prompt) prompt.value = promptText;
    window.scrollTo(0, y);
    refreshStatus();
    if (section() === "progress") refreshStats();
    if (section() === "study") refreshStudy();
    if (section() === "bible") refreshBible();
    if (section() === "vocab") refreshVocab();
    if (section() === "sessions") refreshSessions();
}

function markup() {
    const name = section();
    if (name === "progress") return progressMarkup();
    if (name === "viewer") return viewerMarkup();
    if (name === "study") return studyMarkup();
    if (name === "upload") return uploadMarkup();
    if (name === "bible") return bibleMarkup();
    if (name === "vocab") return vocabMarkup();
    if (name === "sessions") return sessionsMarkup();
    return shelfMarkup();
}

function shelfMarkup() {
    const books = shelf.books || [];
    const filter = currentFilter();
    let html = libraryOpen();
    html += '<div class="toolbar"><button class="primary" type="button" data-add>Add a book</button></div>';
    html += chips(filter);
    if (books.length === 0) {
        html += empty("The shelf is empty.", "Add a book, then keep the page you are on.");
    } else {
        const groups = filter === "all" ? statuses.map((item) => item.id) : [filter];
        const present = groups.filter((status) => books.some((book) => book.status === status));
        let any = false;
        html += '<div class="shelf-board">';
        for (const status of groups) {
            const group = books.filter((book) => book.status === status);
            if (group.length === 0) continue;
            any = true;
            const solo = present.length === 1 ? " is-solo" : "";
            html += `<section class="group ${esc(status)}${solo}">`;
            html += `<div class="group-head"><h2>${esc(labelFor(status))}</h2><span class="group-count">${group.length}</span></div>`;
            for (const book of group) html += card(book);
            html += "</section>";
        }
        html += "</div>";
        if (!any) html += empty("Nothing in " + labelFor(filter) + ".", "Books you move here will show up in this list.");
    }
    html += "</div>";
    return html;
}

function chips(filter) {
    const books = shelf.books || [];
    let html = '<div class="chips" role="tablist" aria-label="Status">';
    html += chip("all", "All", books.length, filter === "all");
    for (const status of statuses) {
        const count = books.filter((book) => book.status === status.id).length;
        html += chip(status.id, status.label, count, filter === status.id);
    }
    html += "</div>";
    return html;
}

function chip(id, label, count, active) {
    return `<button class="chip${active ? " active" : ""}" type="button" data-filter="${esc(id)}" aria-selected="${active ? "true" : "false"}">${esc(label)} ${count}</button>`;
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
    html += placeLine(book);
    if (book.topicName) html += `<p class="meta">${esc(book.topicName)}</p>`;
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

function placeLine(book) {
    if (book.eReader) return '<p class="meta">E-reader</p>';
    if (!book.bookcase) return "";
    return `<p class="meta">${esc(book.bookcase)} · shelf ${book.shelf} · position ${book.position}</p>`;
}

function progressMarkup() {
    const books = shelf.books || [];
    const lib = library(books);
    const [from, to] = bounds();
    let html = libraryOpen("wide");
    html += '<div class="progress-board">';
    html += '<div class="progress-shelf">';
    html += '<div class="block-head"><h2>On the shelf</h2></div>';
    html += '<div class="stats">';
    html += stat(num(lib.total), "Books");
    html += stat(num(lib.counts.done), "Finished");
    html += stat(num(lib.reached), "Pages read");
    html += stat(num(lib.left), "Pages left");
    html += "</div>";
    if (lib.pageCount > 0) {
        const percent = lib.percent == null ? 0 : lib.percent;
        html += '<div class="panel">';
        html += `<div class="panel-line"><span>${num(lib.reached)} of ${num(lib.pageCount)} pages</span><span>${percent}%</span></div>`;
        html += `<div class="meter" role="img" aria-label="${percent} percent of known pages"><span style="width:${percent}%"></span></div>`;
        html += "</div>";
    }
    html += statusTable(books);
    const reading = books.filter((book) => book.status === "reading" && book.pages > 0);
    if (reading.length) {
        html += '<div class="block-head"><h2>Reading now</h2></div>';
        for (const book of reading) {
            const percent = book.percent == null ? 0 : book.percent;
            html += '<div class="panel">';
            html += `<div class="panel-line"><span>${esc(book.title)}</span><span>${percent}%</span></div>`;
            if (book.author) html += `<p class="meta">${esc(book.author)}</p>`;
            html += `<div class="meter"><span style="width:${percent}%"></span></div>`;
            html += `<p class="quiet">${num(book.page)} of ${num(book.pages)}</p>`;
            html += "</div>";
        }
    }
    html += "</div>";
    html += '<div class="progress-time">';
    html += '<div class="block-head"><h2>Over time</h2></div>';
    html += '<p class="quiet">Pages turned counts how far you moved forward in a book. Adding a book records where you already are, and that does not land on the chart.</p>';
    html += '<div class="chips" role="tablist" aria-label="Date range">';
    for (const range of ranges) {
        html += `<button class="chip${rangeKey === range.id ? " active" : ""}" type="button" data-range="${range.id}">${esc(range.label)}</button>`;
    }
    html += "</div>";
    if (rangeKey === "custom") {
        html += '<div class="dates">';
        html += `<label class="field"><span class="field-label">From</span><input id="custom-from" type="date" value="${esc(customFrom)}" /></label>`;
        html += `<label class="field"><span class="field-label">To</span><input id="custom-to" type="date" value="${esc(customTo)}" /></label>`;
        html += "</div>";
    }
    html += `<p class="quiet">${esc(rangeText(from, to))}. Weeks start on Monday.</p>`;
    if (statsError) {
        html += `<p class="form-error">${esc(statsError)}</p>`;
        html += '<button class="secondary" type="button" data-retry-stats>Try again</button>';
    } else if (!stats) {
        html += '<p class="quiet">Adding up the pages…</p>';
    } else {
        html += activityMarkup(stats);
    }
    html += "</div></div></div>";
    return html;
}

function stat(value, label) {
    return `<div class="stat"><b>${esc(value)}</b><span>${esc(label)}</span></div>`;
}

function library(books) {
    const counts = { reading: 0, "to-read": 0, want: 0, done: 0 };
    let pageCount = 0;
    let reached = 0;
    for (const book of books) {
        if (counts[book.status] != null) counts[book.status] += 1;
        pageCount += book.pages || 0;
        reached += Math.min(book.page || 0, book.pages || 0);
    }
    return {
        counts,
        pageCount,
        reached,
        left: Math.max(0, pageCount - reached),
        percent: pagePercent(reached, pageCount),
        total: books.length
    };
}

function statusTable(books) {
    let html = '<div class="table-wrap"><table class="data"><caption class="sr">Books and pages by status</caption><thead><tr><th>Status</th><th class="num">Books</th><th class="num">Pages</th><th class="num">Read</th></tr></thead><tbody>';
    for (const status of statuses) {
        const group = books.filter((book) => book.status === status.id);
        const pages = group.reduce((sum, book) => sum + (book.pages || 0), 0);
        const read = group.reduce((sum, book) => sum + Math.min(book.page || 0, book.pages || 0), 0);
        html += `<tr><td>${esc(status.label)}</td><td class="num">${group.length}</td><td class="num">${num(pages)}</td><td class="num">${num(read)}</td></tr>`;
    }
    html += "</tbody></table></div>";
    return html;
}

function activityMarkup(report) {
    let html = '<div class="stats">';
    html += stat(num(report.turned), "Pages turned");
    html += stat(num(report.finished), "Books finished");
    html += stat(num(report.started), "Books started");
    html += stat(num(report.activeDays), "Active days");
    html += "</div>";
    if (report.turned > 0) {
        const bits = [];
        if (report.activeDays > 0) bits.push("About " + num(report.perActiveDay) + " pages on days you read.");
        if (report.best > 0 && report.bestLabel) bits.push("Best day was " + report.bestLabel + " with " + num(report.best) + " pages.");
        if (bits.length) html += `<p class="quiet">${esc(bits.join(" "))}</p>`;
        html += chart(report.series || []);
    } else {
        html += '<p class="quiet">No pages turned in this range.</p>';
    }
    const finished = (report.activity || []).filter((item) => item.finished);
    if (finished.length) {
        const names = finished.slice(0, 6).map((item) => item.title);
        const extra = finished.length > 6 ? " and " + (finished.length - 6) + " more" : "";
        html += `<p class="quiet">Finished: ${esc(names.join(", ") + extra)}.</p>`;
    }
    const topics = (report.topics || []).filter((item) => item.turned > 0);
    if (topics.length) {
        html += '<div class="table-wrap"><table class="data"><caption class="sr">Pages turned by study topic</caption><thead><tr><th>Study topic</th><th class="num">Pages turned</th></tr></thead><tbody>';
        for (const item of topics) {
            const topic = findTopic(item.id);
            html += `<tr><td>${esc(topic ? topic.name : "Topic")}</td><td class="num">${num(item.turned)}</td></tr>`;
        }
        html += "</tbody></table></div>";
    }
    const rows = report.activity || [];
    if (rows.length) {
        html += '<div class="table-wrap"><table class="data"><caption class="sr">Books in this range</caption><thead><tr><th>Book</th><th class="num">Pages</th><th>Note</th></tr></thead><tbody>';
        for (const item of rows) {
            const note = item.finished ? "Finished" : item.started ? "Started" : "";
            const who = item.author ? `<div class="meta">${esc(item.author)}</div>` : "";
            html += `<tr><td>${esc(item.title)}${who}</td><td class="num">${num(item.turned)}</td><td>${esc(note)}</td></tr>`;
        }
        html += "</tbody></table></div>";
    }
    return html;
}

function chart(series) {
    if (!series.length) return "";
    const maxValue = Math.max(...series.map((point) => point.pages));
    if (maxValue <= 0) return "";
    const max = niceMax(maxValue);
    const count = series.length;
    const slot = count > 14 ? 32 : 52;
    const width = Math.max(640, Math.round(count * slot + 64));
    const height = 210;
    const pad = { l: 46, r: 12, t: 16, b: 36 };
    const innerW = width - pad.l - pad.r;
    const innerH = height - pad.t - pad.b;
    const gap = Math.min(8, (innerW / count) * 0.22);
    const barW = Math.max(4, (innerW - gap * (count - 1)) / count);
    const step = count <= 8 ? 1 : Math.ceil(count / 6);
    let bars = "";
    let labels = "";
    series.forEach((point, index) => {
        const h = (point.pages / max) * innerH;
        const x = pad.l + index * (barW + gap);
        const y = pad.t + innerH - h;
        bars += `<rect x="${x.toFixed(1)}" y="${y.toFixed(1)}" width="${barW.toFixed(1)}" height="${Math.max(h, 0).toFixed(1)}" rx="3"><title>${esc(point.label)}: ${point.pages} pages</title></rect>`;
        if (index % step === 0 || index === count - 1) {
            labels += `<text x="${(x + barW / 2).toFixed(1)}" y="${height - 12}" text-anchor="middle">${esc(point.label)}</text>`;
        }
    });
    const mid = Math.round(max / 2);
    const grid = (value) => {
        const y = pad.t + innerH - (value / max) * innerH;
        return `<line x1="${pad.l}" y1="${y.toFixed(1)}" x2="${width - pad.r}" y2="${y.toFixed(1)}"></line><text x="${pad.l - 8}" y="${(y + 4).toFixed(1)}" text-anchor="end">${value}</text>`;
    };
    const fit = width <= 680 ? " chart-fit" : "";
    return `<div class="chart-wrap"><svg class="${fit.trim()}" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}" role="img" aria-label="${num(maxValue)} pages turned">${grid(0)}${mid > 0 && mid < max ? grid(mid) : ""}${grid(max)}${bars}${labels}</svg></div>`;
}

function niceMax(value) {
    if (value <= 1) return 1;
    const pow = 10 ** Math.floor(Math.log10(value));
    const n = value / pow;
    const nice = n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10;
    return nice * pow;
}

function viewerMarkup() {
    const books = shelf.books || [];
    let html = libraryOpen("wide");
    html += '<p class="quiet">Shelf 0 is the top. Position 0 is the far left. Tap a book to edit it.</p>';
    if (!books.length) {
        html += empty("Nothing on a bookcase yet.", "Add a book, then give it a bookcase or mark it as an e-reader.");
        html += "</div>";
        return html;
    }
    const layout = shelfGroups(books);
    html += '<div class="viewer-board">';
    for (const item of layout.cases) html += bookcase(item);
    if (layout.ereader.length) html += reader(layout.ereader);
    if (layout.loose.length) html += loose(layout.loose);
    html += "</div></div>";
    return html;
}

function shelfGroups(books) {
    const cases = new Map();
    const ereader = [];
    const looseBooks = [];
    for (const book of books) {
        if (book.eReader || book.place === "ereader") {
            ereader.push(book);
            continue;
        }
        const name = (book.bookcase || "").trim();
        if (!name) {
            looseBooks.push(book);
            continue;
        }
        const key = name.toLocaleLowerCase();
        if (!cases.has(key)) cases.set(key, []);
        cases.get(key).push(book);
    }
    const ordered = [...cases.values()].map((list) => ({
        name: caseLabel(list),
        shelves: shelfRows(list)
    })).sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: "base" }));
    ereader.sort((a, b) => a.title.localeCompare(b.title));
    looseBooks.sort((a, b) => a.title.localeCompare(b.title));
    return { cases: ordered, ereader, loose: looseBooks };
}

function caseLabel(list) {
    const counts = new Map();
    for (const book of list) {
        const name = book.bookcase.trim();
        counts.set(name, (counts.get(name) || 0) + 1);
    }
    return [...counts.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]))[0][0];
}

function shelfRows(list) {
    const map = new Map();
    let max = 0;
    for (const book of list) {
        const n = Number.isFinite(book.shelf) ? book.shelf : 0;
        max = Math.max(max, n);
        if (!map.has(n)) map.set(n, []);
        map.get(n).push(book);
    }
    const rows = [];
    if (max <= 8) {
        for (let n = 0; n <= max; n++) rows.push({ n, books: map.get(n) || [] });
    } else {
        for (const n of [...map.keys()].sort((a, b) => a - b)) rows.push({ n, books: map.get(n) });
    }
    for (const row of rows) {
        row.books.sort((a, b) => (a.position - b.position) || a.title.localeCompare(b.title));
    }
    return rows;
}

function bookcase(item) {
    const count = item.shelves.reduce((sum, row) => sum + row.books.length, 0);
    let html = '<section class="case">';
    html += `<div class="viewer-head"><h2>${esc(item.name)}</h2><span class="group-count">${count}</span></div>`;
    html += '<div class="bookcase">';
    for (const row of item.shelves) {
        html += '<div class="plank-face">';
        html += `<span class="plank-index"><span class="sr">Shelf </span>${row.n}</span>`;
        html += '<div class="spines">';
        for (const book of row.books) html += spine(book);
        html += "</div></div>";
    }
    html += "</div></section>";
    return html;
}

function spine(book) {
    const pages = book.pages || 0;
    const width = pages <= 0 ? 2.35 : Math.min(3.25, 1.9 + pages / 650);
    const size = Math.min(0.8, 7.6 / (Math.max((book.title || "").length, 1) * 0.55));
    const label = [book.title, book.author, book.bookcase ? "shelf " + book.shelf + ", position " + book.position : ""].filter(Boolean).join(", ");
    return `<button class="spine" type="button" data-id="${esc(book.id)}" data-edit aria-label="${esc(label)}" style="width:${width.toFixed(2)}rem;font-size:${size.toFixed(2)}rem;background-color:${spineColor(book.id)}">${esc(book.title)}</button>`;
}

function spineColor(id) {
    let n = 0;
    for (const ch of String(id)) n = (n + ch.charCodeAt(0)) % spineColors.length;
    return spineColors[n];
}

function reader(books) {
    let html = '<section class="case">';
    html += `<div class="viewer-head"><h2>E-Reader</h2><span class="group-count">${books.length}</span></div>`;
    html += '<div class="reader"><div class="reader-screen"><div class="reader-top"><span>Library</span><span>' + books.length + "</span></div>";
    for (const book of books) {
        const percent = book.pages > 0 && book.percent != null ? book.percent + "%" : "";
        html += `<button class="reader-book" type="button" data-id="${esc(book.id)}" data-edit>`;
        html += `<strong>${esc(book.title)}</strong>`;
        html += `<span>${esc(book.author || "E-reader")}${percent ? " · " + percent : ""}</span>`;
        html += "</button>";
    }
    html += "</div></div></section>";
    return html;
}

function loose(books) {
    let html = '<section class="case">';
    html += `<div class="viewer-head"><h2>Unorganized</h2><span class="group-count">${books.length}</span></div>`;
    html += '<div class="loose">';
    for (const book of books) html += spine(book);
    html += "</div></section>";
    return html;
}

function studyMarkup() {
    const topics = shelf.topics || [];
    let html = libraryOpen("study");
    html += '<div class="toolbar"><button class="primary" type="button" data-add-topic>Add a topic</button></div>';
    html += '<p class="quiet">Goals count pages turned in the books tagged to that topic. Weeks run Monday through Sunday.</p>';
    if (studyStats) {
        html += `<p class="quiet">This week · ${esc(studyStats.weekLabel || "")}<br>This month · ${esc(studyStats.monthLabel || "")}</p>`;
    }
    if (studyError) html += `<p class="form-error">${esc(studyError)}</p>`;
    if (!topics.length) {
        html += empty("No study topics yet.", "Add a topic, set a weekly or monthly page goal, and tag a book.");
    }
    html += '<div class="study-board">';
    for (const topic of topics) {
        const weekRead = studyStats ? turnedFor(studyStats.week, topic.id) : null;
        const monthRead = studyStats ? turnedFor(studyStats.month, topic.id) : null;
        html += '<article class="topic-card">';
        html += '<div class="book-top"><div>';
        html += `<h3>${esc(topic.name)}</h3>`;
        html += `<p class="meta">${topic.books === 1 ? "1 book" : topic.books + " books"}</p>`;
        html += '</div><button class="text-btn" type="button" data-topic="' + esc(topic.id) + '">Edit</button></div>';
        html += '<div class="topic-goals">';
        html += '<div><div class="block-head"><h2>This week</h2></div>';
        html += goalList((topic.goals || []).filter((goal) => goal.period === "week"), weekRead, "No weekly goal yet.");
        html += '</div><div><div class="block-head"><h2>This month</h2></div>';
        html += goalList((topic.goals || []).filter((goal) => goal.period === "month"), monthRead, "No monthly goal yet.");
        html += "</div></div>";
        const tagged = (shelf.books || []).filter((book) => book.topicId === topic.id);
        if (tagged.length) {
            html += '<p class="tagged">';
            html += tagged.map((book) => `<button class="text-btn" type="button" data-id="${esc(book.id)}" data-edit>${esc(book.title)}</button>`).join(", ");
            html += "</p>";
        }
        html += "</article>";
    }
    html += "</div></div>";
    return html;
}

function goalList(goals, read, fallback) {
    if (!goals.length) return `<p class="quiet">${esc(fallback)}</p>`;
    let html = "";
    for (const goal of goals) {
        const amount = read == null ? "…" : num(read);
        const width = read == null || goal.pages <= 0 ? 0 : Math.max(0, Math.min(100, Math.round((read * 100) / goal.pages)));
        const met = read != null && read >= goal.pages;
        html += '<div class="goal">';
        html += `<div class="goal-label"><span>${esc(goal.note || goal.pages + " pages")}</span><span>${amount} / ${num(goal.pages)}</span></div>`;
        html += `<div class="meter${met ? " met" : ""}"><span style="width:${width}%"></span></div>`;
        html += "</div>";
    }
    return html;
}

function turnedFor(list, id) {
    const row = (list || []).find((item) => item.id === id);
    return row ? row.turned : 0;
}

function uploadMarkup() {
    let html = libraryOpen("wide");
    html += '<div class="upload-board">';
    html += '<div class="upload-csv">';
    html += '<div class="block-head"><h2>Upload</h2></div>';
    html += '<p class="quiet">Bring books in from a spreadsheet. The first row is the header. A row updates a book when the title and author match one already on the shelf.</p>';
    html += '<div class="upload-row">';
    html += '<label class="secondary file-btn">Choose a CSV<input id="csv-file" type="file" accept=".csv,text/csv,text/plain" hidden /></label>';
    html += "</div>";
    html += '<textarea id="csv-text" class="csv-box" spellcheck="false" placeholder="Or paste the CSV here"></textarea>';
    html += '<div class="toolbar"><button class="primary" type="button" data-import>Import</button></div>';
    if (importError) html += `<p class="form-error">${esc(importError)}</p>`;
    if (importNote) html += `<p class="import-note">${esc(importNote)}</p>`;
    if (importErrors.length) {
        html += '<ul class="error-list">';
        for (const error of importErrors) html += `<li>${esc(error)}</li>`;
        html += "</ul>";
    }
    html += "</div>";
    html += '<div class="upload-prompt">';
    html += '<div class="block-head"><h2>AI prompt</h2></div>';
    html += '<p class="quiet">Copy this into an AI, then tell it which books to include. It should answer with a CSV in this shape.</p>';
    html += '<div class="toolbar"><button class="secondary" type="button" data-copy-prompt>Copy AI prompt</button></div>';
    html += '<textarea id="prompt-text" class="prompt-box" readonly spellcheck="false"></textarea>';
    html += "</div></div></div>";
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
    shelfInput.value = "0";
    positionInput.value = "0";
    ereaderInput.checked = false;
    fillTopics("");
    syncPlaceFields();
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
    caseInput.value = book.bookcase || "";
    shelfInput.value = String(book.shelf || 0);
    positionInput.value = String(book.position || 0);
    ereaderInput.checked = !!book.eReader;
    fillTopics(book.topicId);
    syncPlaceFields();
    showError("");
    sheet.showModal();
    titleInput.focus();
}

function fillTopics(selected) {
    const topics = shelf.topics || [];
    topicInput.innerHTML = '<option value="">None</option>' + topics.map((topic) => `<option value="${esc(topic.id)}">${esc(topic.name)}</option>`).join("");
    topicInput.value = selected && topics.some((topic) => topic.id === selected) ? selected : "";
}

function syncPlaceFields() {
    const off = ereaderInput.checked;
    caseInput.disabled = off;
    const placed = !off && caseInput.value.trim().length > 0;
    shelfInput.disabled = !placed;
    positionInput.disabled = !placed;
}

function showError(message) {
    formError.hidden = !message;
    formError.textContent = message || "";
}

function openTopic(id) {
    const topic = id ? findTopic(id) : null;
    editingTopic = topic ? topic.id : null;
    topicDeleteArmed = false;
    topicHeading.textContent = topic ? "Edit topic" : "Add a topic";
    topicSave.textContent = topic ? "Save" : "Add";
    topicDelete.hidden = !topic;
    topicDelete.textContent = "Remove";
    topicNameInput.value = topic ? topic.name : "";
    goalRows.innerHTML = "";
    const goals = topic && topic.goals && topic.goals.length ? topic.goals : [{ period: "week" }, { period: "month" }];
    for (const goal of goals) goalRows.appendChild(goalRow(goal));
    const books = shelf.books || [];
    if (!books.length) {
        topicBooks.innerHTML = '<p class="quiet">Add a book first, then tag it here or from the book.</p>';
    } else {
        topicBooks.innerHTML = books.map((book) => {
            const checked = topic && book.topicId === topic.id ? " checked" : "";
            const author = book.author ? `<small>${esc(book.author)}</small>` : "";
            return `<label><input data-topic-book type="checkbox" value="${esc(book.id)}"${checked} /><span>${esc(book.title)}${author}</span></label>`;
        }).join("");
    }
    showTopicError("");
    topicSheet.showModal();
    topicNameInput.focus();
}

function goalRow(goal) {
    const row = document.createElement("div");
    row.className = "goal-row";
    if (goal.id) row.dataset.goalId = goal.id;
    const period = goal.period === "month" ? "month" : "week";
    row.innerHTML = `<select data-goal-period aria-label="Period"><option value="week"${period === "week" ? " selected" : ""}>Week</option><option value="month"${period === "month" ? " selected" : ""}>Month</option></select>`
        + `<input data-goal-pages type="number" inputmode="numeric" min="1" max="100000" placeholder="Pages" aria-label="Pages" value="${goal.pages ? esc(String(goal.pages)) : ""}" />`
        + `<input data-goal-note maxlength="120" placeholder="Note, optional" aria-label="Note" value="${esc(goal.note || "")}" />`
        + '<button class="icon-btn" type="button" data-remove-goal aria-label="Remove goal">×</button>';
    return row;
}

function goalPayload() {
    const goals = [];
    for (const row of goalRows.querySelectorAll(".goal-row")) {
        const pagesText = row.querySelector("[data-goal-pages]").value.trim();
        const note = row.querySelector("[data-goal-note]").value.trim();
        if (!pagesText && !note) continue;
        const pages = Number(pagesText);
        if (!pagesText || !Number.isFinite(pages) || pages < 1) throw new Error("Each goal needs a page count.");
        goals.push({
            id: row.dataset.goalId || "",
            period: row.querySelector("[data-goal-period]").value,
            pages,
            note
        });
    }
    return goals;
}

function showTopicError(message) {
    topicError.hidden = !message;
    topicError.textContent = message || "";
}

function bibleMarkup() {
    const table = biblePane === "progress" && bibleProgressView === "table" ? " bible-table" : "";
    let html = libraryOpen("bible" + table);
    html += '<div class="chips" role="tablist" aria-label="Bible">';
    html += bibleChip("data-bible-pane", "overview", "Overview", biblePane === "overview");
    html += bibleChip("data-bible-pane", "progress", "Progress", biblePane === "progress");
    html += "</div>";
    if (bibleError) {
        html += `<p class="form-error">${esc(bibleError)}</p>`;
        html += '<button class="secondary" type="button" data-retry-bible>Try again</button>';
    } else if (!bible) {
        html += '<p class="quiet">Loading the Bible…</p>';
    } else if (biblePane === "progress") {
        html += bibleProgressMarkup();
    } else {
        html += bibleOverviewMarkup();
    }
    html += "</div>";
    return html;
}

function bibleChip(attr, id, label, active) {
    return `<button class="chip${active ? " active" : ""}" type="button" ${attr}="${esc(id)}" aria-selected="${active ? "true" : "false"}">${esc(label)}</button>`;
}

function bibleOverviewMarkup() {
    const pace = paceStat(bible);
    let html = '<div class="bible-board">';
    html += '<div class="bible-setup">';
    html += `<p class="lead-copy">${num(bible.bookCount)} books and ${num(bible.chapters)} chapters. Set the day you start counting and how many chapters you want each day. Chapters in Starting were already read, so they stay out of the pace.</p>`;
    html += '<div class="split-fields">';
    html += `<label class="field"><span class="field-label">Start date</span><input id="bible-start" data-bible-field type="date" value="${esc(bible.start || "")}" /></label>`;
    html += `<label class="field"><span class="field-label">Chapters a day</span><input id="bible-pace" data-bible-field type="number" inputmode="numeric" min="1" max="100" value="${bible.pace}" /></label>`;
    html += "</div>";
    html += '<div class="bible-stats">';
    html += stat(prettyDate(bible.goalEnd), "Goal end date");
    html += stat(pace.value, pace.label);
    html += stat(bible.currentEnd ? prettyDate(bible.currentEnd) : "—", "Current end date");
    html += stat(num(bible.chapters), "Chapters");
    html += stat(num(bible.remaining), "Remaining");
    html += stat(num(bible.read), "Chapters read");
    html += stat(num(bible.bookCount), "Books");
    html += stat(num(bible.booksRemaining), "Books remaining");
    html += stat(bible.percent + "%", "Completion");
    html += "</div></div>";
    html += '<div class="bible-bars">';
    html += barBlock("Reading progress", bible.percent, "", bible.remaining < bible.chapters);
    html += '<div class="split-bars">';
    html += barBlock("Notes taken", bible.notesPercent, bible.notes + " of " + bible.bookCount);
    html += barBlock("Study done", bible.studyPercent, bible.study + " of " + bible.bookCount);
    html += "</div></div></div>";
    return html;
}

function bibleProgressMarkup() {
    const books = bible.books || [];
    let html = `<p class="quiet">${esc(bible.percent + "% · " + num(bible.remaining) + " chapters left · " + num(bible.booksRemaining) + " books left")}</p>`;
    html += '<div class="bible-progress-tools">';
    html += '<div class="chips" role="tablist" aria-label="Testament">';
    html += bibleChip("data-bible-testament", "all", "All", bibleTestament === "all");
    html += bibleChip("data-bible-testament", "old", "Old Testament", bibleTestament === "old");
    html += bibleChip("data-bible-testament", "new", "New Testament", bibleTestament === "new");
    html += "</div>";
    html += '<div class="chips" role="tablist" aria-label="Progress view">';
    html += bibleChip("data-bible-view", "table", "Table", bibleProgressView === "table");
    html += bibleChip("data-bible-view", "cards", "Cards", bibleProgressView === "cards");
    html += "</div></div>";
    const groups = bibleTestament === "all" ? ["old", "new"] : [bibleTestament];
    html += bibleProgressView === "table" ? '<div class="scripture-tables">' : "";
    for (const testament of groups) {
        const group = books.filter((book) => book.testament === testament);
        if (group.length === 0) continue;
        const chapters = group.reduce((sum, book) => sum + book.chapters, 0);
        const current = group.reduce((sum, book) => sum + book.current, 0);
        html += '<section class="group">';
        html += `<div class="group-head"><h2>${testament === "old" ? "Old Testament" : "New Testament"}</h2><span class="group-count">${num(current)} / ${num(chapters)}</span></div>`;
        if (bibleProgressView === "table") html += scriptureTable(group);
        else for (const book of group) html += scriptureCard(book);
        html += "</section>";
    }
    if (bibleProgressView === "table") html += "</div>";
    return html;
}

function scriptureTable(books) {
    let html = '<div class="table-wrap scripture-table"><table class="data"><caption class="sr">Bible reading progress</caption><thead><tr>';
    html += "<th>Book</th><th>Chapter</th><th class=\"num\">%</th><th class=\"num\">Start</th><th class=\"num\">Reads</th><th>Notes</th><th>Study</th><th>Links</th>";
    html += "</tr></thead><tbody>";
    for (const book of books) html += scriptureRow(book);
    html += "</tbody></table></div>";
    return html;
}

function scriptureRow(book) {
    const done = book.percent >= 100 ? " is-done" : "";
    let html = `<tr class="scripture${done}" data-bible="${esc(book.id)}">`;
    html += `<td class="scripture-name">${esc(book.name)}</td>`;
    html += '<td><div class="scripture-step">';
    html += '<button class="step" type="button" data-bible-step="-1" aria-label="Previous chapter in ' + esc(book.name) + '">−</button>';
    html += `<label><span class="sr">Current chapter in ${esc(book.name)}</span><input data-bible-current data-bible-field type="number" inputmode="numeric" min="0" max="${book.chapters}" value="${book.current}" /></label>`;
    html += `<span class="of">of ${book.chapters}</span>`;
    html += '<button class="step" type="button" data-bible-step="1" aria-label="Next chapter in ' + esc(book.name) + '">+</button>';
    html += "</div></td>";
    html += `<td class="num pct">${book.percent}%</td>`;
    html += `<td class="num"><label><span class="sr">Starting chapter in ${esc(book.name)}</span><input data-bible-starting data-bible-field type="number" inputmode="numeric" min="0" max="${book.chapters}" value="${book.starting}" /></label></td>`;
    html += `<td class="num"><label><span class="sr">Times read ${esc(book.name)}</span><input data-bible-reads data-bible-field type="number" inputmode="numeric" min="0" max="99" value="${book.reads}" /></label></td>`;
    html += `<td class="scripture-check"><label class="check"><input data-bible-notes type="checkbox"${book.notes ? " checked" : ""} /><span class="sr">Notes for ${esc(book.name)}</span></label></td>`;
    html += `<td class="scripture-check"><label class="check"><input data-bible-study type="checkbox"${book.study ? " checked" : ""} /><span class="sr">Study for ${esc(book.name)}</span></label></td>`;
    html += '<td class="scripture-links">';
    html += `<a href="${esc(book.readUrl)}" target="_blank" rel="noopener noreferrer">Read</a>`;
    html += `<a href="${esc(book.studyUrl)}" target="_blank" rel="noopener noreferrer">Commentary</a>`;
    html += "</td></tr>";
    return html;
}

function scriptureCard(book) {
    const done = book.percent >= 100 ? " is-done" : "";
    const met = book.percent >= 100 ? " met" : "";
    let html = `<article class="book scripture${done}" data-bible="${esc(book.id)}">`;
    html += '<div class="book-top"><h3 class="book-title">' + esc(book.name) + '</h3>';
    html += `<span class="pct">${book.percent}%</span></div>`;
    html += `<div class="meter${met}"><span style="width:${Math.min(book.percent, 100)}%"></span></div>`;
    html += '<div class="page-row">';
    html += '<button class="step" type="button" data-bible-step="-1" aria-label="Previous chapter">−</button>';
    html += `<label><span class="sr">Current chapter in ${esc(book.name)}</span><input data-bible-current data-bible-field type="number" inputmode="numeric" min="0" max="${book.chapters}" value="${book.current}" /></label>`;
    html += `<span class="of">of ${book.chapters}</span>`;
    html += '<button class="step" type="button" data-bible-step="1" aria-label="Next chapter">+</button>';
    html += "</div>";
    html += '<div class="scripture-tools">';
    html += `<label class="mini-field"><span>Starting</span><input data-bible-starting data-bible-field type="number" inputmode="numeric" min="0" max="${book.chapters}" value="${book.starting}" aria-label="Starting chapter in ${esc(book.name)}" /></label>`;
    html += `<label class="mini-field"><span>Times read</span><input data-bible-reads data-bible-field type="number" inputmode="numeric" min="0" max="99" value="${book.reads}" aria-label="Times read ${esc(book.name)}" /></label>`;
    html += `<label class="check"><input data-bible-notes type="checkbox"${book.notes ? " checked" : ""} /><span>Notes</span></label>`;
    html += `<label class="check"><input data-bible-study type="checkbox"${book.study ? " checked" : ""} /><span>Study</span></label>`;
    html += '<span class="scripture-links">';
    html += `<a href="${esc(book.readUrl)}" target="_blank" rel="noopener noreferrer">Read</a>`;
    html += `<a href="${esc(book.studyUrl)}" target="_blank" rel="noopener noreferrer">Commentary</a>`;
    html += "</span></div></article>";
    return html;
}

function stat(value, label) {
    return `<div class="stat"><b>${esc(value)}</b><span>${esc(label)}</span></div>`;
}

function barBlock(label, percent, detail, started) {
    const width = Math.max(0, Math.min(percent, 100));
    const met = percent >= 100 ? " met" : "";
    const sliver = started && width === 0 ? " is-started" : "";
    const extra = detail ? `<p class="meta">${esc(detail)}</p>` : "";
    return `<section class="bar-block"><div class="block-head"><h2>${esc(label)}</h2><b>${percent}%</b></div>${extra}<div class="meter${met}"><span class="${sliver.trim()}" style="width:${width}%"></span></div></section>`;
}

function paceStat(plan) {
    const start = parseYmd(plan.start);
    const today = parseYmd(plan.today);
    if (start && today && start > today) return { value: prettyDate(plan.start), label: "Counting starts" };
    if (plan.currentPace == null) return { value: "—", label: "Current pace" };
    const pace = plan.currentPace;
    return { value: String(pace), label: pace === 1 ? "chapter a day" : "chapters a day" };
}

function prettyDate(value) {
    const date = parseYmd(value);
    if (!date) return "—";
    return date.toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });
}

function bibleBook(id) {
    return ((bible && bible.books) || []).find((book) => book.id === id);
}

function commitBibleSettings() {
    if (!bible) return;
    const start = document.getElementById("bible-start");
    const paceInput = document.getElementById("bible-pace");
    let pace = clampCount(paceInput ? paceInput.value : bible.pace, 100);
    if (pace < 1) pace = 1;
    if (paceInput) paceInput.value = String(pace);
    bible.start = start ? start.value : bible.start || "";
    bible.pace = pace;
    foldBible(bible);
    saveBible("/api/bible", { start: bible.start, pace: bible.pace });
}

function commitBibleBook(book, patch, renderNow) {
    if (patch.current != null) book.current = clampCount(patch.current, book.chapters);
    if (patch.starting != null) book.starting = clampCount(patch.starting, book.chapters);
    if (patch.reads != null) book.reads = clampCount(patch.reads, 99);
    if (patch.notes != null) book.notes = !!patch.notes;
    if (patch.study != null) book.study = !!patch.study;
    book.percent = book.chapters ? roundAway(book.current * 100 / book.chapters) : 0;
    bibleLinks(book);
    foldBible(bible);
    if (renderNow !== false) render();
    saveBible("/api/bible/" + encodeURIComponent(book.id), {
        starting: book.starting,
        current: book.current,
        reads: book.reads,
        notes: !!book.notes,
        study: !!book.study
    });
}

function bibleLinks(book) {
    const readChapter = book.current >= book.chapters ? 1 : book.current + 1;
    const studyChapter = book.current <= 0 ? 1 : Math.min(book.current, book.chapters);
    const slug = book.id === "song-of-solomon" ? "songs" : book.id.replace(/-/g, "_");
    book.readUrl = "https://www.biblegateway.com/passage/?search=" + encodeURIComponent(book.name + " " + readChapter);
    book.studyUrl = "https://biblehub.com/commentaries/" + slug + "/" + studyChapter + ".htm";
}

function foldBible(view) {
    const books = view.books || [];
    let chapters = 0;
    let current = 0;
    let starting = 0;
    let notes = 0;
    let study = 0;
    let done = 0;
    for (const book of books) {
        chapters += book.chapters;
        current += book.current;
        starting += book.starting;
        if (book.notes) notes += 1;
        if (book.study) study += 1;
        const percent = book.chapters ? roundAway(book.current * 100 / book.chapters) : 0;
        book.percent = percent;
        if (percent >= 100) done += 1;
    }
    view.chapters = chapters;
    view.remaining = chapters - current;
    view.read = current - starting;
    view.bookCount = books.length;
    view.booksRemaining = books.length - done;
    view.percent = chapters ? roundAway(current * 100 / chapters) : 0;
    view.notes = notes;
    view.notesPercent = books.length ? Math.floor(notes * 100 / books.length) : 0;
    view.study = study;
    view.studyPercent = books.length ? Math.floor(study * 100 / books.length) : 0;
    const today = parseYmd(view.today);
    if (today && view.pace > 0) view.goalEnd = ymd(addDays(today, roundAway(view.remaining / view.pace)));
    else view.goalEnd = "";
    const start = parseYmd(view.start);
    if (today && start) {
        const elapsed = Math.round((today.getTime() - start.getTime()) / 86400000);
        if (elapsed > 0) {
            view.currentPace = roundAway(view.read / elapsed);
            view.currentEnd = view.currentPace > 0 ? ymd(addDays(today, roundAway(view.remaining / view.currentPace))) : "";
        } else {
            view.currentPace = null;
            view.currentEnd = "";
        }
    } else {
        view.currentPace = null;
        view.currentEnd = "";
    }
}

function clampCount(value, max) {
    const number = Math.round(Number(value));
    if (!Number.isFinite(number) || number < 0) return 0;
    if (number > max) return max;
    return number;
}

function roundAway(value) {
    const sign = value < 0 ? -1 : 1;
    return sign * Math.round(Math.abs(value));
}

function bibleQuery(path) {
    const tz = -new Date().getTimezoneOffset();
    const join = path.indexOf("?") >= 0 ? "&" : "?";
    return path + join + "zone=" + encodeURIComponent(timeZone()) + "&tz=" + encodeURIComponent(String(tz));
}

function saveBible(url, body) {
    const mine = ++latest;
    const run = queue.then(() => saveBibleNow(url, body, mine));
    queue = run.then(() => {}, () => {});
    return run;
}

async function saveBibleNow(url, body, mine) {
    refreshStatus("Saving…");
    try {
        const response = await fetch(bibleQuery(url), {
            method: "PUT",
            cache: "no-store",
            headers: { Accept: "application/json", "Content-Type": "application/json" },
            body: JSON.stringify(body)
        });
        const data = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(data.error || "Could not save.");
        if (mine !== latest) return data;
        bible = data;
        bibleError = "";
        render();
        refreshStatus();
        return data;
    } catch (error) {
        if (mine !== latest) return null;
        refreshStatus(error.message || "Could not save.", true);
        return null;
    }
}

function refreshBible() {
    if (section() !== "bible") return;
    if (bible || bibleError || bibleFlight) return;
    bibleFlight = true;
    const token = ++bibleToken;
    const key = bibleQuery("/api/bible");
    fetch(key, { cache: "no-store", headers: { Accept: "application/json" } })
        .then(async (response) => {
            const data = await response.json().catch(() => ({}));
            if (token !== bibleToken) return;
            if (!response.ok) throw new Error(data.error || "Could not load the Bible.");
            bible = data;
            bibleError = "";
        })
        .catch((error) => {
            if (token !== bibleToken) return;
            bible = null;
            bibleError = error.message || "Could not load the Bible.";
        })
        .finally(() => {
            if (token !== bibleToken) return;
            bibleFlight = false;
            if (section() === "bible") render();
        });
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

function takeShelf(data) {
    shelf = data || { books: [], topics: [] };
    shelf.books = shelf.books || [];
    shelf.topics = shelf.topics || [];
    stats = null;
    statsKey = "";
    statsError = "";
    studyStats = null;
    studyKey = "";
    studyError = "";
}

function statsUrl() {
    const [from, to] = bounds();
    const tz = -new Date().getTimezoneOffset();
    return "/api/stats?from=" + encodeURIComponent(iso(from))
        + "&to=" + encodeURIComponent(iso(to))
        + "&zone=" + encodeURIComponent(timeZone())
        + "&tz=" + encodeURIComponent(String(tz))
        + "&shelf=" + encodeURIComponent(shelf.updatedAt || "");
}

async function refreshStats() {
    if (section() !== "progress") return;
    const key = statsUrl();
    if (statsKey === key && (stats || statsError)) return;
    if (statsFlight === key) return;
    statsFlight = key;
    const token = ++statsToken;
    try {
        const response = await fetch(key, { cache: "no-store", headers: { Accept: "application/json" } });
        const data = await response.json().catch(() => ({}));
        if (token !== statsToken) return;
        if (!response.ok) throw new Error(data.error || "Could not add up the pages.");
        stats = data;
        statsError = "";
        statsKey = key;
    } catch (error) {
        if (token !== statsToken) return;
        stats = null;
        statsError = error.message || "Could not add up the pages.";
        statsKey = key;
    } finally {
        if (statsFlight === key) statsFlight = "";
    }
    if (token === statsToken && section() === "progress") render();
}

async function refreshStudy() {
    if (section() !== "study") return;
    const key = (shelf.updatedAt || "none") + "|" + timeZone();
    if (studyKey === key && (studyStats || studyError)) return;
    if (studyFlight === key) return;
    studyFlight = key;
    const token = ++studyToken;
    const tz = -new Date().getTimezoneOffset();
    try {
        const response = await fetch("/api/study?zone=" + encodeURIComponent(timeZone()) + "&tz=" + encodeURIComponent(String(tz)), { cache: "no-store", headers: { Accept: "application/json" } });
        const data = await response.json().catch(() => ({}));
        if (token !== studyToken) return;
        if (!response.ok) throw new Error(data.error || "Could not load study goals.");
        studyStats = data;
        studyError = "";
        studyKey = key;
    } catch (error) {
        if (token !== studyToken) return;
        studyStats = null;
        studyError = error.message || "Could not load study goals.";
        studyKey = key;
    } finally {
        if (studyFlight === key) studyFlight = "";
    }
    if (token === studyToken && section() === "study") render();
}

async function runImport() {
    if (!csvDraft.trim()) {
        importError = "Paste a CSV or choose a file.";
        importNote = "";
        render();
        return;
    }
    try {
        importError = "";
        await send("/api/import", { body: { csv: csvDraft }, importing: true });
    } catch (error) {
        importError = error.message;
        importNote = "";
        render();
    }
}

function importSummary(data) {
    const parts = [
        data.created === 1 ? "Added 1 book" : "Added " + (data.created || 0) + " books",
        "updated " + (data.updated || 0)
    ];
    if (data.unchanged) parts.push(data.unchanged + " already on the shelf");
    if (data.skipped) parts.push(data.skipped + " skipped");
    return parts.join(", ") + ".";
}

async function copyPrompt() {
    const text = promptText || (document.getElementById("prompt-text") || {}).value || "";
    if (!text) {
        refreshStatus("The prompt is not loaded yet.", true);
        return;
    }
    try {
        await navigator.clipboard.writeText(text);
        refreshStatus("Prompt copied.");
    } catch {
        const area = document.getElementById("prompt-text");
        if (area) {
            area.focus();
            area.select();
        }
        refreshStatus("Select the prompt and copy it.", true);
    }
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
        cache: "no-store",
        headers: {
            Accept: "application/json",
            ...(options.body == null ? {} : { "Content-Type": "application/json" })
        },
        body: options.body == null ? undefined : JSON.stringify(options.body)
    });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) {
        const message = data.error || "Could not save.";
        refreshStatus(message, true);
        throw new Error(message);
    }
    if (mine !== latest) return data;
    if (options.importing) {
        takeShelf(data.shelf || { books: [], topics: [] });
        importNote = importSummary(data);
        importErrors = data.errors || [];
        importError = "";
        if (!importErrors.length) csvDraft = "";
    } else {
        takeShelf(data);
    }
    render();
    refreshStatus();
    return data;
}

function vocabMarkup() {
    const words = (vocab && vocab.words) || [];
    const review = (vocab && vocab.review) || [];
    let html = libraryOpen("vocab");
    if (vocabError && !vocab) {
        html += `<p class="form-error">${esc(vocabError)}</p>`;
        html += '<button class="secondary" type="button" data-vocab-retry>Try again</button>';
    } else if (!vocab) {
        html += '<p class="quiet">Loading…</p>';
    } else if (words.length === 0) {
        html += empty("No words yet.", "Add a word. Once a few are in, three of them show up here to review.");
    } else {
        const line = words.length < 3
            ? "These are all the words so far. Add more and the reminder will pick three."
            : "Three words to refresh. Confidence runs from 1 (new) to 5 (familiar). A higher number shows up less often.";
        html += `<p class="lead-copy">${line}</p>`;
        html += '<div class="vocab-review">';
        for (const entry of review) html += vocabCard(entry);
        html += "</div>";
        if (words.length > 3) html += '<button class="secondary vocab-next" type="button" data-vocab-next>New words</button>';
    }
    if (vocab) {
        html += '<div class="vocab-board">';
        html += '<div class="vocab-side">';
        html += '<div class="group-head"><h2>Add a word</h2></div>';
        html += vocabAddMarkup();
        html += "</div>";
        if (words.length) html += vocabListMarkup(words);
        html += "</div>";
    }
    html += "</div>";
    return html;
}

function vocabCard(entry) {
    const meaning = entry.meaning ? esc(entry.meaning) : "No meaning yet.";
    const appeared = entry.appeared ? prettyDate(entry.appeared) : "not yet";
    let html = `<article class="vocab-card" data-vocab="${esc(entry.id)}">`;
    html += '<div class="vocab-card-top"><div>';
    html += `<h3 class="vocab-word">${esc(entry.word)}</h3>`;
    html += `<p class="vocab-meaning${entry.meaning ? "" : " is-empty"}">${meaning}</p>`;
    html += "</div>";
    html += `<a class="secondary vocab-search" data-vocab-search href="${esc(vocabSearch(entry.word))}" target="_blank" rel="noopener noreferrer">Search</a>`;
    html += "</div>";
    html += `<div class="confidence" role="group" aria-label="Confidence for ${esc(entry.word)}"><span>Confidence</span>`;
    for (let level = 1; level <= 5; level++) {
        const on = entry.confidence === level;
        html += `<button type="button" data-vocab-level="${level}" class="${on ? "active" : ""}" aria-pressed="${on ? "true" : "false"}">${level}</button>`;
    }
    html += "</div>";
    html += `<p class="meta">Added ${esc(prettyDate(entry.added))} · Last appeared ${esc(appeared)}</p>`;
    html += "</article>";
    return html;
}

function vocabAddMarkup() {
    let html = '<form id="vocab-add" class="vocab-add">';
    html += `<input id="vocab-word" maxlength="80" autocomplete="off" spellcheck="false" placeholder="Word" aria-label="Word" value="${esc(vocabDraft.word)}" required />`;
    html += `<input id="vocab-meaning" maxlength="400" autocomplete="off" placeholder="Meaning" aria-label="Meaning" value="${esc(vocabDraft.meaning)}" />`;
    html += '<label class="vocab-confidence">Confidence<select id="vocab-confidence" aria-label="Confidence">';
    for (let level = 1; level <= 5; level++) {
        html += `<option value="${level}"${String(level) === String(vocabDraft.confidence) ? " selected" : ""}>${level}</option>`;
    }
    html += "</select></label>";
    html += '<button class="primary" type="submit">Add</button>';
    html += "</form>";
    if (vocabFormError) html += `<p class="form-error">${esc(vocabFormError)}</p>`;
    return html;
}

function vocabListMarkup(words) {
    let html = '<section class="vocab-all">';
    html += `<div class="group-head"><h2>All words</h2><span class="group-count">${words.length}</span></div>`;
    for (const entry of words) html += vocabRow(entry);
    html += "</section>";
    return html;
}

function vocabRow(entry) {
    const armed = vocabRemove === entry.id;
    let html = `<article class="vocab-row" data-vocab="${esc(entry.id)}">`;
    html += '<div class="vocab-row-grid">';
    html += `<label class="wide">Word<input data-vocab-field data-vocab-word maxlength="80" autocomplete="off" spellcheck="false" value="${esc(entry.word)}" /></label>`;
    html += `<label class="wide">Meaning<input data-vocab-field data-vocab-meaning maxlength="400" autocomplete="off" value="${esc(entry.meaning)}" /></label>`;
    html += `<label>Added<input data-vocab-field data-vocab-added type="date" value="${esc(entry.added)}" /></label>`;
    html += `<label>Last appeared<input data-vocab-field data-vocab-appeared type="date" value="${esc(entry.appeared)}" /></label>`;
    html += '<label>Confidence<select data-vocab-field data-vocab-confidence>';
    for (let level = 1; level <= 5; level++) {
        html += `<option value="${level}"${entry.confidence === level ? " selected" : ""}>${level}</option>`;
    }
    html += "</select></label></div>";
    html += '<div class="vocab-row-actions">';
    html += `<a class="text-btn" data-vocab-search href="${esc(vocabSearch(entry.word))}" target="_blank" rel="noopener noreferrer">Search</a>`;
    html += `<button class="text-btn" type="button" data-vocab-remove>${armed ? "Remove?" : "Remove"}</button>`;
    html += "</div></article>";
    return html;
}

function vocabSearch(word) {
    return "https://www.google.com/search?q=" + encodeURIComponent(word || "");
}

function vocabEntry(id) {
    return ((vocab && vocab.words) || []).find((entry) => entry.id === id);
}

function vocabReady(data) {
    const count = ((data && data.words) || []).length;
    return ((data && data.review) || []).length === Math.min(3, count);
}

function applyVocab(id, next) {
    for (const list of [vocab && vocab.words, vocab && vocab.review]) {
        const entry = (list || []).find((item) => item.id === id);
        if (!entry) continue;
        entry.word = next.word;
        entry.meaning = next.meaning;
        entry.added = next.added;
        entry.appeared = next.appeared;
        entry.confidence = next.confidence;
    }
}

function commitVocab(id, patch, renderNow) {
    const entry = vocabEntry(id);
    if (!entry || !vocab) return;
    const next = {
        word: patch.word != null ? String(patch.word) : entry.word,
        meaning: patch.meaning != null ? String(patch.meaning) : entry.meaning,
        added: patch.added != null ? String(patch.added) : entry.added,
        appeared: patch.appeared != null ? String(patch.appeared) : entry.appeared,
        confidence: patch.confidence != null ? Number(patch.confidence) : entry.confidence
    };
    next.word = next.word.trim().replace(/\s+/g, " ");
    next.meaning = next.meaning.trim().replace(/\s+/g, " ");
    if (!next.word) {
        render();
        refreshStatus("Add a word.", true);
        return;
    }
    if (!next.added || !parseYmd(next.added)) {
        render();
        refreshStatus("Use a real date added.", true);
        return;
    }
    if (next.appeared && !parseYmd(next.appeared)) {
        render();
        refreshStatus("Use a real last appeared date, or leave it blank.", true);
        return;
    }
    if (!Number.isInteger(next.confidence) || next.confidence < 1 || next.confidence > 5) {
        render();
        refreshStatus("Confidence is a number from 1 to 5.", true);
        return;
    }
    if (entry.word === next.word && entry.meaning === next.meaning && entry.added === next.added && entry.appeared === next.appeared && entry.confidence === next.confidence) return;
    applyVocab(id, next);
    if (renderNow !== false) render();
    saveVocab("/api/vocab/" + encodeURIComponent(id), { method: "PUT", body: next });
}

async function addVocabWord() {
    const wordInput = document.getElementById("vocab-word");
    const meaningInput = document.getElementById("vocab-meaning");
    const confidenceInput = document.getElementById("vocab-confidence");
    const word = (wordInput ? wordInput.value : vocabDraft.word).trim().replace(/\s+/g, " ");
    const meaning = (meaningInput ? meaningInput.value : vocabDraft.meaning).trim().replace(/\s+/g, " ");
    const confidence = Number(confidenceInput ? confidenceInput.value : vocabDraft.confidence) || 1;
    if (!word) {
        vocabFormError = "Add a word.";
        render();
        return;
    }
    vocabFormError = "";
    try {
        const data = await saveVocab("/api/vocab", {
            method: "POST",
            body: { word, meaning, confidence, added: ymd(new Date()) }
        });
        if (!data) return;
        vocabDraft = { word: "", meaning: "", confidence: "1" };
        if (!vocabReady(data)) await drawVocab(false);
        else render();
    } catch (error) {
        vocabFormError = error.message || "Could not add that word.";
        render();
    }
}

async function removeVocab(id) {
    vocabRemove = "";
    try {
        const data = await saveVocab("/api/vocab/" + encodeURIComponent(id), { method: "DELETE" });
        if (data && !vocabReady(data)) await drawVocab(false);
    } catch (error) {
        refreshStatus(error.message || "Could not remove that word.", true);
    }
}

function drawVocab(fresh) {
    const day = ymd(new Date());
    vocabFlight = true;
    vocabError = "";
    return saveVocab("/api/vocab/draw", { method: "POST", body: { on: day, fresh: !!fresh } })
        .finally(() => { vocabFlight = false; });
}

function refreshVocab() {
    if (section() !== "vocab") return;
    if (vocabFlight) return;
    const day = ymd(new Date());
    if (vocab && vocabDay === day) return;
    if (vocabError && !vocab) return;
    drawVocab(false);
}

function saveVocab(url, options) {
    const mine = ++latest;
    const run = queue.then(() => saveVocabNow(url, options || {}, mine));
    queue = run.then(() => {}, () => {});
    return run;
}

async function saveVocabNow(url, options, mine) {
    refreshStatus("Saving…");
    const response = await fetch(url, {
        method: options.method || "POST",
        cache: "no-store",
        headers: {
            Accept: "application/json",
            ...(options.body == null ? {} : { "Content-Type": "application/json" })
        },
        body: options.body == null ? undefined : JSON.stringify(options.body)
    });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) {
        const message = data.error || "Could not save.";
        refreshStatus(message, true);
        if (mine === latest && url.indexOf("/api/vocab/draw") >= 0 && !vocab) vocabError = message;
        throw new Error(message);
    }
    if (mine !== latest) return data;
    vocab = data || { words: [], review: [] };
    vocab.words = vocab.words || [];
    vocab.review = vocab.review || [];
    vocabDay = data.today || ymd(new Date());
    vocabError = "";
    vocabFormError = "";
    render();
    refreshStatus();
    return data;
}

function emptySessionDraft() {
    return {
        date: ymd(new Date()),
        kind: "bible",
        bookId: "",
        bibleBookId: "mark",
        passage: "",
        pages: "",
        chapter: "",
        minutes: "30",
        summary: "",
        quote: "",
        question: "",
        markRead: true
    };
}

function sessionsQuery(path) {
    const tz = -new Date().getTimezoneOffset();
    const join = path.indexOf("?") >= 0 ? "&" : "?";
    return path + join + "zone=" + encodeURIComponent(timeZone()) + "&tz=" + encodeURIComponent(String(tz));
}

function sessionsMarkup() {
    let html = libraryOpen("sessions");
    html += '<p class="quiet">Log each reading session: date, passage, minutes, a 3-sentence summary from memory, one quote, and one question. Weeks run Monday through Sunday.</p>';
    if (sessionsError) {
        html += `<p class="form-error">${esc(sessionsError)}</p>`;
        html += '<button class="secondary" type="button" data-retry-sessions>Try again</button>';
    } else if (!sessions) {
        html += '<p class="quiet">Loading sessions…</p></div>';
        return html;
    } else {
        html += '<div class="session-stats">';
        html += stat(String(sessions.streak || 0), "Day streak");
        html += stat(String(sessions.pagesThisWeek || 0), "Pages this week");
        html += stat(String(sessions.minutesThisWeek || 0), "Minutes this week");
        html += stat(String(sessions.sessionsThisWeek || 0), "Sessions this week");
        html += "</div>";
        html += sessionFormMarkup();
        const rows = sessions.sessions || [];
        if (!rows.length) {
            html += empty("No sessions yet.", "After you read, close the book and write the summary from memory.");
        } else {
            html += '<div class="session-list">';
            for (const row of rows) html += sessionCard(row);
            html += "</div>";
        }
    }
    html += "</div>";
    return html;
}

function sessionFormMarkup() {
    const draft = sessionDraft || emptySessionDraft();
    const books = (sessions && sessions.books) || [];
    const bibleBooks = (sessions && sessions.bibleBooks) || [];
    let html = '<form class="session-form" id="session-add">';
    html += '<div class="split-fields">';
    html += `<label class="field"><span class="field-label">Date</span><input id="session-date" type="date" value="${esc(draft.date)}" required /></label>`;
    html += '<label class="field"><span class="field-label">Kind</span><select id="session-kind">';
    html += `<option value="bible"${draft.kind === "bible" ? " selected" : ""}>Bible</option>`;
    html += `<option value="book"${draft.kind === "book" ? " selected" : ""}>Great book</option>`;
    html += "</select></label></div>";
    if (draft.kind === "book") {
        html += '<label class="field"><span class="field-label">Book</span><select id="session-book">';
        html += '<option value="">Pick a book</option>';
        for (const book of books) {
            html += `<option value="${esc(book.id)}"${draft.bookId === book.id ? " selected" : ""}>${esc(book.title)}</option>`;
        }
        html += "</select></label>";
        html += `<label class="field"><span class="field-label">Pages this session</span><input id="session-pages" type="number" inputmode="numeric" min="0" max="2000" value="${esc(draft.pages)}" /></label>`;
    } else {
        html += '<label class="field"><span class="field-label">Bible book</span><select id="session-bible">';
        for (const book of bibleBooks) {
            html += `<option value="${esc(book.id)}"${draft.bibleBookId === book.id ? " selected" : ""}>${esc(book.name)}</option>`;
        }
        html += "</select></label>";
        html += `<label class="field"><span class="field-label">Chapter</span><input id="session-chapter" type="number" inputmode="numeric" min="0" max="150" value="${esc(draft.chapter)}" /></label>`;
        html += `<label class="check"><input id="session-mark" type="checkbox"${draft.markRead ? " checked" : ""} /><span>Mark this chapter read on the Bible tab</span></label>`;
    }
    html += `<label class="field"><span class="field-label">Passage</span><input id="session-passage" maxlength="200" value="${esc(draft.passage)}" placeholder="Optional, such as Mark 1 or pages 12-22" /></label>`;
    html += `<label class="field"><span class="field-label">Minutes</span><input id="session-minutes" type="number" inputmode="numeric" min="1" max="600" value="${esc(draft.minutes)}" required /></label>`;
    html += `<label class="field"><span class="field-label">Summary from memory</span><textarea id="session-summary" rows="4" maxlength="4000" required placeholder="Three sentences, written before you check.">${esc(draft.summary)}</textarea></label>`;
    html += `<label class="field"><span class="field-label">Quote worth keeping</span><textarea id="session-quote" rows="2" maxlength="1000">${esc(draft.quote)}</textarea></label>`;
    html += `<label class="field"><span class="field-label">Question it raised</span><textarea id="session-question" rows="2" maxlength="1000">${esc(draft.question)}</textarea></label>`;
    if (sessionFormError) html += `<p class="form-error">${esc(sessionFormError)}</p>`;
    html += '<div class="toolbar"><button class="primary" type="submit">Save session</button></div>';
    html += "</form>";
    return html;
}

function sessionCard(row) {
    let html = '<article class="session-card">';
    html += `<div class="book-top"><h3>${esc(row.passage || row.title)}</h3><span class="meta">${esc(row.date)}</span></div>`;
    html += `<p class="meta">${esc(row.kind === "bible" ? "Bible" : "Book")} · ${esc(String(row.minutes))} min`;
    if (row.pages) html += ` · ${esc(String(row.pages))} pages`;
    if (row.chapter) html += ` · chapter ${esc(String(row.chapter))}`;
    html += "</p>";
    html += `<p>${esc(row.summary)}</p>`;
    if (row.quote) html += `<p class="quiet">Quote: ${esc(row.quote)}</p>`;
    if (row.question) html += `<p class="quiet">Question: ${esc(row.question)}</p>`;
    html += `<button class="text-btn" type="button" data-session-remove="${esc(row.id)}">Remove</button>`;
    html += "</article>";
    return html;
}

function readSessionDraft() {
    const kind = document.getElementById("session-kind");
    return {
        date: (document.getElementById("session-date") || {}).value || ymd(new Date()),
        kind: kind && kind.value === "book" ? "book" : "bible",
        bookId: (document.getElementById("session-book") || {}).value || "",
        bibleBookId: (document.getElementById("session-bible") || {}).value || "mark",
        passage: (document.getElementById("session-passage") || {}).value || "",
        pages: (document.getElementById("session-pages") || {}).value || "",
        chapter: (document.getElementById("session-chapter") || {}).value || "",
        minutes: (document.getElementById("session-minutes") || {}).value || "30",
        summary: (document.getElementById("session-summary") || {}).value || "",
        quote: (document.getElementById("session-quote") || {}).value || "",
        question: (document.getElementById("session-question") || {}).value || "",
        markRead: !!(document.getElementById("session-mark") || {}).checked
    };
}

async function refreshSessions() {
    if (section() !== "sessions") return;
    if (sessionsFlight) return;
    if (sessions && !sessionsError) return;
    sessionsFlight = true;
    const token = ++sessionsToken;
    try {
        const response = await fetch(sessionsQuery("/api/sessions"), { cache: "no-store", headers: { Accept: "application/json" } });
        const data = await response.json().catch(() => ({}));
        if (token !== sessionsToken) return;
        if (!response.ok) throw new Error(data.error || "Could not load sessions.");
        sessions = data;
        sessions.sessions = sessions.sessions || [];
        sessions.books = sessions.books || [];
        sessions.bibleBooks = sessions.bibleBooks || [];
        sessionsError = "";
        if (!sessionDraft.date) sessionDraft = emptySessionDraft();
        if (sessions.today) sessionDraft.date = sessionDraft.date || sessions.today;
    } catch (error) {
        if (token !== sessionsToken) return;
        sessionsError = error.message || "Could not load sessions.";
    } finally {
        if (token === sessionsToken) sessionsFlight = false;
        if (section() === "sessions") render();
    }
}

async function addSession() {
    sessionDraft = readSessionDraft();
    sessionFormError = "";
    const body = {
        date: sessionDraft.date,
        kind: sessionDraft.kind,
        bookId: sessionDraft.bookId,
        bibleBookId: sessionDraft.bibleBookId,
        passage: sessionDraft.passage,
        pages: Number(sessionDraft.pages || 0),
        chapter: Number(sessionDraft.chapter || 0),
        minutes: Number(sessionDraft.minutes || 0),
        summary: sessionDraft.summary,
        quote: sessionDraft.quote,
        question: sessionDraft.question,
        markRead: sessionDraft.kind === "bible" && sessionDraft.markRead
    };
    try {
        const response = await fetch(sessionsQuery("/api/sessions"), {
            method: "POST",
            cache: "no-store",
            headers: { Accept: "application/json", "Content-Type": "application/json" },
            body: JSON.stringify(body)
        });
        const data = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(data.error || "Could not save.");
        sessions = data;
        sessionDraft = emptySessionDraft();
        if (sessions.today) sessionDraft.date = sessions.today;
        bible = null;
        render();
        refreshStatus();
    } catch (error) {
        sessionFormError = error.message || "Could not save.";
        render();
    }
}

async function removeSession(id) {
    if (!id) return;
    if (sessionRemove !== id) {
        sessionRemove = id;
        refreshStatus("Press Remove again to delete that session.");
        return;
    }
    sessionRemove = "";
    try {
        const response = await fetch(sessionsQuery("/api/sessions/" + encodeURIComponent(id)), {
            method: "DELETE",
            cache: "no-store",
            headers: { Accept: "application/json" }
        });
        const data = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(data.error || "Could not save.");
        sessions = data;
        render();
        refreshStatus();
    } catch (error) {
        refreshStatus(error.message || "Could not save.", true);
    }
}

async function boot() {
    try {
        const [booksResponse, promptResponse] = await Promise.all([
            fetch("/api/books", { cache: "no-store", headers: { Accept: "application/json" } }),
            fetch("/api/import/prompt", { cache: "no-store", headers: { Accept: "text/plain" } })
        ]);
        const data = await booksResponse.json().catch(() => ({}));
        if (!booksResponse.ok) throw new Error(data.error || "Could not load the shelf.");
        shelf = data;
        shelf.books = shelf.books || [];
        shelf.topics = shelf.topics || [];
        if (promptResponse.ok) promptText = await promptResponse.text();
        render();
    } catch (error) {
        app.innerHTML = `<div class="library"><p class="form-error">${esc(error.message || "Could not load the shelf.")}</p></div>`;
        refreshStatus(error.message || "Could not load the shelf.", true);
    }
}

boot();
