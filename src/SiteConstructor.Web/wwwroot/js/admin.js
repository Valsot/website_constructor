// Связь конструктора страниц с предпросмотром (iframe #preview).
window.adminPreview = {
    _ref: null,
    listen: function (dotnetRef) {
        this._ref = dotnetRef;
        if (this._bound) return;
        this._bound = true;
        window.addEventListener("message", function (e) {
            if (e.origin !== location.origin || !e.data || e.data.type !== "select-block") return;
            if (window.adminPreview._ref) window.adminPreview._ref.invokeMethodAsync("SelectFromPreview", e.data.id);
        });
    },
    frame: function () { return document.getElementById("preview"); },
    // Предпросмотр «как на компьютере»: iframe шириной 1360 px, уменьшенный под ширину колонки.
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
    reload: function (blockId) {
        var f = this.frame();
        if (!f || !f.contentWindow) return;
        try {
            var url = new URL(f.contentWindow.location.href);
            url.hash = "b" + blockId;
            f.contentWindow.sessionStorage.setItem("preview-scroll:" + url.pathname, String(f.contentWindow.scrollY));
            f.contentWindow.location.replace(url.toString());
            f.contentWindow.location.reload();
        } catch (err) { f.src = f.src; }
    },
    scrollTo: function (blockId) {
        var f = this.frame();
        if (f && f.contentWindow) f.contentWindow.postMessage({ type: "scroll-to", id: blockId }, location.origin);
    }
};

window.addEventListener("resize", function () { window.adminPreview.fit(); });
new MutationObserver(function () { window.adminPreview.fit(); }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ["data-width"] });
