// Предпросмотр внутри конструктора: клик по блоку выбирает его в форме, ссылки не уводят со страницы,
// после автосохранения страница перезагружается на том же месте.
(function () {
    "use strict";
    var inFrame = window.parent && window.parent !== window;
    var key = "preview-scroll:" + location.pathname;

    function highlight(id) {
        document.querySelectorAll("[data-block-id].pv-on").forEach(function (el) { el.classList.remove("pv-on"); });
        var el = document.querySelector('[data-block-id="' + id + '"]');
        if (el) el.classList.add("pv-on");
        return el;
    }

    document.querySelectorAll(".reveal").forEach(function (el) { el.classList.add("in"); });

    var saved = sessionStorage.getItem(key);
    if (saved !== null) {
        sessionStorage.removeItem(key);
        window.scrollTo(0, parseInt(saved, 10));
        var m = /^#b(\d+)$/.exec(location.hash);
        if (m) highlight(m[1]);
    } else {
        var m2 = /^#b(\d+)$/.exec(location.hash);
        if (m2) { var el = highlight(m2[1]); if (el) el.scrollIntoView({ block: "start" }); }
    }
    window.addEventListener("beforeunload", function () { sessionStorage.setItem(key, String(window.scrollY)); });

    if (!inFrame) return;
    document.documentElement.classList.add("in-constructor");
    document.addEventListener("click", function (e) {
        var block = e.target.closest("[data-block-id]");
        var link = e.target.closest("a, button[type=submit], summary");
        if (link && link.tagName !== "SUMMARY") e.preventDefault();
        if (block) {
            highlight(block.getAttribute("data-block-id"));
            window.parent.postMessage({ type: "select-block", id: parseInt(block.getAttribute("data-block-id"), 10) }, location.origin);
        }
    }, true);
    window.addEventListener("message", function (e) {
        if (e.origin !== location.origin || !e.data) return;
        if (e.data.type === "scroll-to") {
            var el = highlight(e.data.id);
            if (el) el.scrollIntoView({ behavior: "smooth", block: "start" });
        }
    });
})();
