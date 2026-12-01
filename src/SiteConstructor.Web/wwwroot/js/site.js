// Небольшие улучшения публичного сайта. Без этого скрипта сайт работает: меню, формы и вопросы — на чистом HTML.
(function () {
    "use strict";
    var isStatic = !!document.querySelector('meta[name="site-static"]');

    // Предпросмотр на GitHub Pages: плашка с переключением вёрсток и ссылкой на скриншоты админки.
    var variantsMeta = document.querySelector('meta[name="site-variants"]');
    if (variantsMeta) {
        var bar = document.createElement("nav");
        bar.className = "variant-bar";
        bar.setAttribute("aria-label", "Варианты вёрстки");
        var label = document.createElement("span");
        label.textContent = "Демо конструктора:";
        bar.appendChild(label);
        variantsMeta.content.split(";").forEach(function (pair) {
            var i = pair.indexOf("=");
            if (i < 0) return;
            var a = document.createElement("a");
            a.textContent = pair.slice(0, i);
            a.href = pair.slice(i + 1);
            bar.appendChild(a);
        });
        // Текущий вариант — с самым длинным совпадающим началом адреса (кроме ссылки на скриншоты админки).
        var best = null;
        bar.querySelectorAll("a").forEach(function (a) {
            var h = a.getAttribute("href");
            if (location.pathname.indexOf(h) === 0 && (!best || h.length > best.getAttribute("href").length)) best = a;
        });
        if (best) best.className = "on";
        document.body.appendChild(bar);
    }

    // Шапка: белый фон после прокрутки.
    function onScroll() {
        var h = document.querySelector("[data-header]");
        if (h) h.classList.toggle("scrolled", window.scrollY > 8);
    }
    window.addEventListener("scroll", onScroll, { passive: true });

    // Привязка к элементу — один раз (siteInit вызывается повторно, когда страницу перерисовывает демо в браузере).
    function once(el, key) {
        if (el.dataset["bound" + key]) return false;
        el.dataset["bound" + key] = "1";
        return true;
    }
    var io = "IntersectionObserver" in window ? new IntersectionObserver(function (entries) {
        entries.forEach(function (e) {
            if (e.isIntersecting) { e.target.classList.add("in"); io.unobserve(e.target); }
        });
    }, { rootMargin: "0px 0px -8% 0px" }) : null;

    function init() {
    onScroll();
    var header = document.querySelector("[data-header]");

    // Мобильное меню.
    var toggle = document.querySelector("[data-menu-toggle]");
    if (toggle && header && once(toggle, "Menu")) {
        toggle.addEventListener("click", function () {
            var open = header.classList.toggle("menu-open");
            toggle.setAttribute("aria-expanded", open ? "true" : "false");
        });
        header.querySelectorAll(".mobile-menu a").forEach(function (a) {
            a.addEventListener("click", function () { header.classList.remove("menu-open"); toggle.setAttribute("aria-expanded", "false"); });
        });
    }

    // Появление блоков при прокрутке.
    document.querySelectorAll(".reveal").forEach(function (el) {
        if (!once(el, "Reveal")) return;
        if (io) io.observe(el); else el.classList.add("in");
    });

    // «Показать ещё N услуг».
    document.querySelectorAll("[data-more-button]").forEach(function (btn) {
        if (!once(btn, "More")) return;
        btn.addEventListener("click", function () {
            var section = btn.closest(".container");
            section.querySelectorAll("[data-more-item]").forEach(function (el) { el.hidden = false; el.classList.add("in"); });
            btn.parentElement.remove();
        });
    });

    // Лента отзывов: кнопки, точки, по кругу.
    document.querySelectorAll(".blk-reviews").forEach(function (section) {
        var slider = section.querySelector("[data-slider]");
        var cards = slider ? slider.querySelectorAll(".review") : [];
        var dots = section.querySelectorAll("[data-dots] i");
        if (!slider || cards.length === 0 || !once(slider, "Slider")) return;
        function step() { return cards.length > 1 ? cards[1].offsetLeft - cards[0].offsetLeft : slider.clientWidth; }
        function current() { return Math.round(slider.scrollLeft / step()); }
        function go(index) {
            var n = cards.length;
            var max = slider.scrollWidth - slider.clientWidth - 2;
            if (index < 0) index = n - 1;
            if (index >= n || (index > current() && slider.scrollLeft >= max)) index = 0;
            slider.scrollTo({ left: index * step(), behavior: "smooth" });
        }
        section.querySelectorAll("[data-slide]").forEach(function (b) {
            b.addEventListener("click", function () { go(current() + parseInt(b.getAttribute("data-slide"), 10)); });
        });
        slider.addEventListener("scroll", function () {
            var i = Math.min(current(), dots.length - 1);
            dots.forEach(function (d, k) { d.classList.toggle("on", k === i); });
        }, { passive: true });
    });

    // Форма заявки: отправка без перезагрузки. На статической копии (GitHub Pages) сервера нет — показываем пояснение.
    document.querySelectorAll("[data-lead-form]").forEach(function (form) {
        if (!once(form, "Form")) return;
        var errorBox = form.querySelector("[data-form-error]");
        function showError(text) { if (errorBox) { errorBox.textContent = text; errorBox.hidden = false; } }
        form.addEventListener("submit", function (ev) {
            ev.preventDefault();
            if (errorBox) errorBox.hidden = true;
            if (isStatic) {
                showError("Это демонстрационная копия сайта: заявки здесь не отправляются. На установленном сайте заявка попадёт в админку, раздел «Заявки».");
                return;
            }
            var button = form.querySelector("button[type=submit]");
            button.disabled = true;
            fetch(form.action, { method: "POST", body: new FormData(form), headers: { "Accept": "application/json" } })
                .then(function (r) { return r.json(); })
                .then(function (res) {
                    if (res.ok) {
                        var ok = document.createElement("p");
                        ok.className = "form-ok";
                        ok.setAttribute("role", "status");
                        ok.textContent = form.getAttribute("data-success");
                        form.replaceWith(ok);
                    } else {
                        showError(res.error || "Не удалось отправить заявку. Позвоните нам.");
                        button.disabled = false;
                    }
                })
                .catch(function () { showError("Нет связи с сайтом. Попробуйте ещё раз или позвоните нам."); button.disabled = false; });
        });
    });
    }

    window.siteInit = init;
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
})();
