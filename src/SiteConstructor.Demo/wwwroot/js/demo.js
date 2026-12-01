// Мост демо-админки: localStorage, связь конструктора с предпросмотром (iframe), навигация демо-сайта, файлы.
window.scDemo = {
    load: function (key) {
        try { return localStorage.getItem(key); } catch (e) { return null; }
    },
    save: function (key, value) {
        try { localStorage.setItem(key, value); return null; } catch (e) { return String(e && e.message || e); }
    },
    // Предпросмотр и демо-сайт перечитывают данные, когда админка их сохранила (событие storage в других окнах).
    onStorage: function (ref) {
        window.addEventListener("storage", function (e) {
            if (e.key && e.key.indexOf("site-constructor-demo:") === 0) ref.invokeMethodAsync("Reload");
        });
    },
    // ── Конструктор ──
    listenPreview: function (ref) {
        window.addEventListener("message", function (e) {
            if (e.origin !== location.origin || !e.data || e.data.type !== "select-block") return;
            ref.invokeMethodAsync("SelectFromPreview", e.data.id);
        });
        window.addEventListener("resize", scDemo.fit);
    },
    scrollPreview: function (id) {
        var f = document.getElementById("preview");
        if (f && f.contentWindow) f.contentWindow.postMessage({ type: "scroll-to", id: id }, location.origin);
    },
    // Предпросмотр «как на компьютере»: iframe шириной 1360 px, уменьшенный под колонку.
    fit: function () {
        document.querySelectorAll(".preview-frame-wrap").forEach(function (wrap) {
            var f = wrap.querySelector("iframe");
            if (!f) return;
            var phone = f.dataset.width && f.dataset.width !== "0";
            var w = phone ? parseInt(f.dataset.width, 10) : 1360;
            var scale = phone ? 1 : Math.min(1, wrap.clientWidth / w);
            f.style.width = w + "px";
            f.style.height = (wrap.clientHeight / scale) + "px";
            f.style.transform = scale < 1 ? "scale(" + scale + ")" : "";
            f.style.transformOrigin = "0 0";
            wrap.style.justifyContent = scale < 1 ? "flex-start" : "center";
        });
    },
    // ── Предпросмотр внутри конструктора ──
    previewSetup: function () {
        document.documentElement.classList.add("in-constructor");
        document.addEventListener("click", function (e) {
            var block = e.target.closest("[data-block-id]");
            var link = e.target.closest("a, button[type=submit]");
            if (link) e.preventDefault();
            if (block) {
                scDemo.highlight(block.getAttribute("data-block-id"));
                window.parent.postMessage({ type: "select-block", id: parseInt(block.getAttribute("data-block-id"), 10) }, location.origin);
            }
        }, true);
        window.addEventListener("message", function (e) {
            if (e.origin !== location.origin || !e.data || e.data.type !== "scroll-to") return;
            var el = scDemo.highlight(e.data.id);
            if (el) el.scrollIntoView({ behavior: "smooth", block: "start" });
        });
    },
    highlight: function (id) {
        scDemo._sel = id;
        document.querySelectorAll("[data-block-id].pv-on").forEach(function (el) { el.classList.remove("pv-on"); });
        var el = document.querySelector('[data-block-id="' + id + '"]');
        if (el) el.classList.add("pv-on");
        return el;
    },
    // После перерисовки сайта: оживить меню, ленты, появление (site.js).
    afterRender: function (revealAll) {
        if (window.siteInit) window.siteInit();
        if (revealAll) document.querySelectorAll(".reveal").forEach(function (el) { el.classList.add("in"); });
        if (scDemo._sel !== undefined && scDemo._sel !== null) scDemo.highlight(scDemo._sel);
    },
    // ── Демо-сайт: ссылки /адрес остаются внутри демо ──
    siteSetup: function (ref) {
        document.addEventListener("click", function (e) {
            var a = e.target.closest("a[href]");
            if (!a || a.target === "_blank" || a.hasAttribute("data-out")) return;
            var href = a.getAttribute("href");
            var base = document.baseURI.replace(/\/$/, "");
            if (href.indexOf(base) === 0) href = href.slice(base.length) || "/";
            if (href.charAt(0) !== "/" || href.charAt(1) === "/") return;
            e.preventDefault();
            ref.invokeMethodAsync("Go", href);
        });
    },
    scrollToHash: function (hash) {
        if (!hash) { window.scrollTo(0, 0); return; }
        var el = document.getElementById(hash.replace(/^#/, ""));
        if (el) el.scrollIntoView(); else window.scrollTo(0, 0);
    },
    download: function (fileName, text) {
        var blob = new Blob([text], { type: "application/json" });
        var a = document.createElement("a");
        a.href = URL.createObjectURL(blob);
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        setTimeout(function () { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
    },
    mode: function () { return window.scDemoMode; }
};
