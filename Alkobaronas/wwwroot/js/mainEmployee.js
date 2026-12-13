/* ==========================================================================
   Employee page logic: product add/edit/delete, promotions modal + calendar.
   Data comes from MySQL through window.EMPLOYEE (see Views/Employee/Index.cshtml);
   changes are sent as JSON to EmployeeController and the page reloads.
   ========================================================================== */
(function () {
    'use strict';

    var D = window.EMPLOYEE || { today: '', products: [], discounts: [], urls: {} };

    /* ---------- small helpers ---------- */
    function byId(id) { return document.getElementById(id); }
    function pad(n) { return String(n).padStart(2, '0'); }
    function fmt(d) { return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()); }
    function parse(iso) { return new Date(iso + 'T00:00:00'); }
    function addDays(iso, n) { var d = parse(iso); d.setDate(d.getDate() + n); return fmt(d); }
    function nice(iso) { return parse(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }); }
    function num(v, fallback) {
        var n = Number(String(v == null ? '' : v).trim().replace(',', '.'));
        return Number.isFinite(n) ? n : fallback;
    }
    function esc(s) {
        return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }
    function findProduct(id) { return D.products.find(function (p) { return p.id === id; }); }
    function findDiscount(id) { return D.discounts.find(function (x) { return x.id === id; }); }

    /* ---------- success messages (survive the page reload through sessionStorage) ---------- */
    function showToast(msg) {
        var box = byId('toasts');
        if (!box) return;
        var t = document.createElement('div');
        t.className = 'toast-m';
        t.innerHTML = '<i class="fas fa-check-circle"></i>' + esc(msg);
        box.appendChild(t);
        setTimeout(function () { t.classList.add('in'); }, 20);
        setTimeout(function () {
            t.classList.remove('in');
            setTimeout(function () { t.remove(); }, 350);
        }, 4500);
    }
    function reloadWithToast(msg) {
        try { sessionStorage.setItem('employeeToast', msg); } catch (ex) { }
        location.reload();
    }
    try {
        var pending = sessionStorage.getItem('employeeToast');
        if (pending) { sessionStorage.removeItem('employeeToast'); showToast(pending); }
    } catch (ex) { }

    /* POST json -> true when saved (page then reloads), false after showing the error */
    async function send(url, body) {
        try {
            var res = await fetch(url, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(body)
            });
            if (res.ok) return true;
            var err = await res.json().catch(function () { return {}; });
            alert(err.message || ('Request failed (' + res.status + ').'));
        } catch (ex) {
            console.error(ex);
            alert('Network error - could not reach the server.');
        }
        return false;
    }

    /* ---------- navbar / back-to-top ---------- */
    window.addEventListener('scroll', function () {
        var nav = byId('nav');
        if (nav) nav.classList.toggle('scrolled', window.scrollY > 60);
        var btt = byId('btt');
        if (btt) btt.classList.toggle('show', window.scrollY > 300);
    });

    /* ---------- generic modal handling ---------- */
    function openModal(el) { el.classList.add('show'); document.body.style.overflow = 'hidden'; }
    function closeModals() {
        document.querySelectorAll('.pm-ov.show').forEach(function (m) { m.classList.remove('show'); });
        document.body.style.overflow = '';
    }
    document.querySelectorAll('.pm-ov').forEach(function (m) {
        m.addEventListener('click', function (e) { if (e.target === m) closeModals(); });
    });
    document.querySelectorAll('[data-close]').forEach(function (b) { b.addEventListener('click', closeModals); });
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape') closeModals(); });

    /* ---------- search box + category filter (work together) ---------- */
    var curFilter = 'all';
    function applyFilter() {
        var q = (byId('productSearch').value || '').trim().toLowerCase();
        var shown = 0;
        document.querySelectorAll('.mwrap').forEach(function (w) {
            var okCat = curFilter === 'all' ||
                (curFilter === 'sale' ? w.getAttribute('data-sale') === '1' : w.getAttribute('data-c') === curFilter);
            var okName = !q || (w.getAttribute('data-name') || '').indexOf(q) !== -1;
            var show = okCat && okName;
            w.classList.toggle('gone', !show);
            if (show) shown++;
        });
        var none = byId('noProducts');
        if (none) none.style.display = (shown === 0 && D.products.length > 0) ? '' : 'none';
    }
    document.querySelectorAll('.filtbtn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            curFilter = this.getAttribute('data-f');
            var self = this;
            document.querySelectorAll('.filtbtn').forEach(function (b) { b.classList.toggle('active', b === self); });
            applyFilter();
        });
    });
    byId('productSearch').addEventListener('input', applyFilter);

    /* ==========================================================================
       PRODUCT MODAL (add + edit + delete)
       ========================================================================== */
    var pPop = byId('productPop'), pForm = byId('productForm'), pf = pForm.elements;

    function openProduct(p) {
        var edit = !!p;
        pForm.reset();
        byId('productTitle').innerHTML = edit
            ? '<i class="fas fa-edit text-warning me-2"></i> Edit Product'
            : '<i class="fas fa-plus-circle text-success me-2"></i> Add New Product';
        pf['Id'].value = edit ? p.id : 0;

        if (edit) {
            pf['Pavadinimas'].value = p.name;
            pf['KategorijaId'].value = p.categoryId;
            pf['Turis'].value = p.volume;
            pf['Kaina'].value = Number(p.price).toFixed(2);
            pf['DidmenineKaina'].value = Number(p.bulk).toFixed(2);
            pf['Likutis'].value = p.stock;
            pf['MinimalusLikutis'].value = p.minStock;
            pf['Aprasymas'].value = p.desc || '';
        }
        byId('productEditExtras').style.display = edit ? '' : 'none';
        pForm.dataset.productId = edit ? p.id : '';
        openModal(pPop);
    }

    byId('openAddProductBtn').addEventListener('click', function () { openProduct(null); });

    document.querySelectorAll('.mcard').forEach(function (card) {
        card.addEventListener('click', function () {
            var p = findProduct(parseInt(card.getAttribute('data-id'), 10));
            if (p) openProduct(p);
        });
    });

    pForm.addEventListener('submit', async function (e) {
        e.preventDefault();
        var btn = pForm.querySelector('button[type="submit"]');
        btn.disabled = true;
        var wasEdit = (parseInt(pf['Id'].value, 10) || 0) > 0;
        var productId = parseInt(pf['Id'].value, 10) || 0;
        var ok = await send(productId > 0 ? D.urls.editProduct : D.urls.addProduct, {
            id: parseInt(pf['Id'].value, 10) || 0,
            pavadinimas: pf['Pavadinimas'].value,
            kategorijaId: parseInt(pf['KategorijaId'].value, 10) || 0,
            turis: num(pf['Turis'].value, 0),
            kaina: num(pf['Kaina'].value, 0),
            didmenineKaina: num(pf['DidmenineKaina'].value, 0),
            likutis: Math.trunc(num(pf['Likutis'].value, 0)),
            minimalusLikutis: Math.trunc(num(pf['MinimalusLikutis'].value, 0)),
            aprasymas: pf['Aprasymas'].value
        });
        if (ok) {
            btn.innerHTML = '<i class="fas fa-check me-2"></i> Saved!';
            reloadWithToast(wasEdit ? 'Product was successfully edited.' : 'Product was successfully saved.');
        }
        else { btn.disabled = false; }
    });

    byId('pDelete').addEventListener('click', async function () {
        var id = parseInt(pForm.dataset.productId, 10);
        var p = findProduct(id);
        if (!p) return;
        if (!confirm('Delete "' + p.name + '" and all of its promotions? This cannot be undone.')) return;
        this.disabled = true;
        if (await send(D.urls.deleteProduct, { id: id })) reloadWithToast('Product was successfully deleted.');
        else this.disabled = false;
    });

    byId('pAddPromo').addEventListener('click', function () {
        var id = parseInt(pForm.dataset.productId, 10);
        closeModals();
        openDiscount(null, { type: 'product', productId: id });
    });

    /* ==========================================================================
       PROMOTION MODAL (add + edit + delete) with live schedule overview
       ========================================================================== */
    var dPop = byId('discountPop'), dForm = byId('discountForm'), df = dForm.elements;

    /* Searchable drop-down: the <select> stays in the form (hidden) and holds the value;
       a text box + list in front of it lets the user type to narrow the options. */
    function plain(t) {
        return String(t || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();   // "Svyturys" finds "Švyturys"
    }
    function makeCombo(select) {
        var wrap = document.createElement('div');
        wrap.className = 'combo';
        var input = document.createElement('input');
        input.type = 'text';
        input.className = 'form-control bg-dark text-light border-secondary';
        input.placeholder = select.getAttribute('data-combo') || 'Type to search...';
        input.autocomplete = 'off';
        var list = document.createElement('ul');
        list.className = 'combo-list';
        select.parentNode.insertBefore(wrap, select);
        wrap.appendChild(input);
        wrap.appendChild(list);
        wrap.appendChild(select);
        select.style.display = 'none';

        var items = [], hi = -1;
        function label() { var o = select.options[select.selectedIndex]; return o ? o.text : ''; }
        function sync() { input.value = label(); }
        function close() { wrap.classList.remove('open'); hi = -1; }
        function render(q) {
            var nq = plain(q);
            list.innerHTML = '';
            items = [];
            Array.prototype.forEach.call(select.options, function (o) {
                if (nq && plain(o.text).indexOf(nq) === -1) return;
                var li = document.createElement('li');
                li.textContent = o.text;
                li.setAttribute('data-v', o.value);
                if (o.value === select.value) li.classList.add('active');
                list.appendChild(li);
                items.push(li);
            });
            if (!items.length) {
                var e = document.createElement('li');
                e.className = 'empty';
                e.textContent = 'Nothing found';
                list.appendChild(e);
            }
            hi = -1;
            wrap.classList.add('open');
        }
        function choose(v) {
            select.value = v;
            select.dispatchEvent(new Event('change'));
            sync();
            close();
        }
        function move(step) {
            if (!items.length) return;
            if (hi >= 0) items[hi].classList.remove('active');
            hi = (hi + step + items.length) % items.length;
            items[hi].classList.add('active');
            items[hi].scrollIntoView({ block: 'nearest' });
        }

        input.addEventListener('focus', function () { input.select(); render(''); });
        input.addEventListener('click', function () { if (!wrap.classList.contains('open')) render(''); });
        input.addEventListener('input', function () { render(input.value); });
        input.addEventListener('keydown', function (e) {
            if (e.key === 'ArrowDown') { e.preventDefault(); if (!wrap.classList.contains('open')) render(input.value); else move(1); }
            else if (e.key === 'ArrowUp') { e.preventDefault(); move(-1); }
            else if (e.key === 'Enter') {
                e.preventDefault();
                if (wrap.classList.contains('open') && items.length) choose(items[hi >= 0 ? hi : 0].getAttribute('data-v'));
            }
            else if (e.key === 'Escape') { if (wrap.classList.contains('open')) { e.stopPropagation(); sync(); close(); } }
        });
        list.addEventListener('mousedown', function (e) {
            e.preventDefault();                                   // keep focus so the blur handler does not fire first
            var li = e.target.closest('li[data-v]');
            if (li) choose(li.getAttribute('data-v'));
        });
        input.addEventListener('blur', function () { sync(); close(); });

        select._comboSync = sync;
        sync();
    }
    makeCombo(df['PrekeId']);
    makeCombo(df['KategorijaId']);
    function syncCombos() { df['PrekeId']._comboSync(); df['KategorijaId']._comboSync(); }

    function curType() { return dForm.querySelector('input[name="TaikomaTipas"]:checked').value; }

    function setType(t) {
        dForm.querySelector('input[name="TaikomaTipas"][value="' + t + '"]').checked = true;
        byId('dProductWrap').style.display = t === 'product' ? '' : 'none';
        byId('dCategoryWrap').style.display = t === 'category' ? '' : 'none';
    }

    function openDiscount(d, preset) {
        var edit = !!d;
        preset = preset || {};
        dForm.reset();
        byId('discountTitle').innerHTML = edit
            ? '<i class="fas fa-edit text-warning me-2"></i> Edit Promotion'
            : '<i class="fas fa-percent text-warning me-2"></i> New Promotion';
        df['Id'].value = edit ? d.id : 0;

        setType(edit ? (d.productId ? 'product' : 'category') : (preset.type || 'product'));

        var start = edit ? d.start : (preset.start || D.today);
        df['PradziosData'].value = start;
        df['PabaigosData'].value = edit ? d.end : addDays(start, 7);
        df['PabaigosData'].min = start;

        if (edit) {
            df['Procentas'].value = d.percent;
            df['Aktyvi'].checked = !!d.active;
            if (d.productId) df['PrekeId'].value = d.productId; else df['KategorijaId'].value = d.categoryId;
        } else {
            if (preset.productId) df['PrekeId'].value = preset.productId;
            if (preset.categoryId) df['KategorijaId'].value = preset.categoryId;
        }

        byId('dDelete').style.display = edit ? '' : 'none';
        byId('dDelete').dataset.id = edit ? d.id : '';

        syncCombos();
        refreshSchedule();
        openModal(dPop);
    }

    /* Which existing promotions touch the product/category being edited, and do the chosen dates clash? */
    function refreshSchedule() {
        var t = curType();
        var pid = parseInt(df['PrekeId'].value, 10) || 0;
        var cid = parseInt(df['KategorijaId'].value, 10) || 0;
        var selfId = parseInt(df['Id'].value, 10) || 0;
        var s = df['PradziosData'].value, e = df['PabaigosData'].value;

        var prod = t === 'product' ? findProduct(pid) : null;
        var catOfProduct = prod ? prod.categoryId : 0;

        var related = D.discounts.filter(function (x) {
            if (x.id === selfId) return false;
            if (t === 'product') return x.productId === pid || (x.categoryId && x.categoryId === catOfProduct);
            var xp = x.productId ? findProduct(x.productId) : null;
            return x.categoryId === cid || (xp && xp.categoryId === cid);
        });

        var blocked = false;
        var willBeOn = !!df['Aktyvi'].checked;
        var rows = related.map(function (x) {
            var same = t === 'product' ? x.productId === pid : x.categoryId === cid;
            var clash = !!(x.active && s && e && x.start <= e && x.end >= s);
            if (clash && same && willBeOn) blocked = true;
            var note = !x.active ? ' &mdash; switched off'
                : clash ? (same ? (willBeOn ? ' &mdash; overlaps these dates (not allowed)' : ' &mdash; overlaps these dates')
                                : ' &mdash; overlaps, the higher % wins') : '';
            return '<div class="sched-i ' + (clash && same && willBeOn ? 'bad' : clash ? 'warn' : '') + '">' +
                '<strong>' + esc(x.target) + '</strong> &middot; -' + x.percent + '%<br>' +
                '<small>' + nice(x.start) + ' &rarr; ' + nice(x.end) + note + '</small></div>';
        });

        byId('discSchedule').innerHTML = rows.length
            ? '<div class="sched-t">Promotions already scheduled for this selection:</div>' + rows.join('')
            : '<span class="sched-ok"><i class="fas fa-check-circle"></i> No other promotions scheduled for this selection.</span>';
        dForm.dataset.blocked = blocked ? '1' : '';
    }

    ['PrekeId', 'KategorijaId'].forEach(function (n) { df[n].addEventListener('change', refreshSchedule); });
    dForm.querySelectorAll('input[name="TaikomaTipas"]').forEach(function (r) {
        r.addEventListener('change', function () { setType(curType()); refreshSchedule(); });
    });
    df['PradziosData'].addEventListener('change', function () {
        df['PabaigosData'].min = df['PradziosData'].value;
        if (df['PabaigosData'].value && df['PabaigosData'].value < df['PradziosData'].value) {
            df['PabaigosData'].value = df['PradziosData'].value;
        }
        refreshSchedule();
    });
    df['PabaigosData'].addEventListener('change', refreshSchedule);
    df['Aktyvi'].addEventListener('change', refreshSchedule);

    dForm.addEventListener('submit', async function (e) {
        e.preventDefault();
        refreshSchedule();
        if (dForm.dataset.blocked === '1') {
            alert('This product/category already has a promotion on some of these days. Pick other dates, or edit the existing promotion.');
            return;
        }
        var type = curType();
        var btn = dForm.querySelector('button[type="submit"]');
        btn.disabled = true;
        var wasEditD = (parseInt(df['Id'].value, 10) || 0) > 0;
        var ok = await send(type === 'category' ? D.urls.saveCategoryDiscount : D.urls.saveProductDiscount, {
            id: parseInt(df['Id'].value, 10) || 0,
            procentas: Math.trunc(num(df['Procentas'].value, 0)),
            aktyvi: !!df['Aktyvi'].checked,
            taikomaTipas: type,
            prekeId: type === 'product' ? (parseInt(df['PrekeId'].value, 10) || 0) : 0,
            kategorijaId: type === 'category' ? (parseInt(df['KategorijaId'].value, 10) || 0) : 0,
            pradziosData: df['PradziosData'].value,
            pabaigosData: df['PabaigosData'].value
        });
        if (ok) {
            var what = type === 'category' ? 'category' : 'product';
            reloadWithToast(wasEditD ? 'Promotion for the ' + what + ' was successfully updated.'
                                     : 'Promotion was successfully applied to the ' + what + '.');
        } else btn.disabled = false;
    });

    async function deleteDiscount(id) {
        var d = findDiscount(id);
        if (!d) return;
        if (!confirm('Delete this promotion?')) return;
        var url = d.productId ? D.urls.deleteProductDiscount : D.urls.deleteCategoryDiscount;
        if (await send(url, { id: id })) reloadWithToast('Promotion was successfully deleted.');
    }
    byId('dDelete').addEventListener('click', function () { deleteDiscount(parseInt(this.dataset.id, 10)); });

    ['openDiscountBtn', 'openDiscountBtn2'].forEach(function (id) {
        byId(id).addEventListener('click', function () { openDiscount(null); });
    });
    document.querySelectorAll('.btn-edit-discount').forEach(function (b) {
        b.addEventListener('click', function () {
            var d = findDiscount(parseInt(b.getAttribute('data-id'), 10));
            if (d) openDiscount(d);
        });
    });
    document.querySelectorAll('.btn-delete-discount').forEach(function (b) {
        b.addEventListener('click', function () { deleteDiscount(parseInt(b.getAttribute('data-id'), 10)); });
    });

    /* ==========================================================================
       PROMOTIONS CALENDAR (month grid, Monday first)
       ========================================================================== */
    var PALETTE = ['#e8281a', '#2e86de', '#27ae60', '#8e44ad', '#e67e22', '#16a085', '#c0392b', '#2c3e50'];
    var todayDate = parse(D.today || fmt(new Date()));
    var calY = todayDate.getFullYear(), calM = todayDate.getMonth();

    function chip(x) {
        var tip = x.target + ' - -' + x.percent + '% - ' + nice(x.start) + ' to ' + nice(x.end) + (x.active ? '' : ' (switched off)');
        return '<span class="cal-chip" data-id="' + x.id + '" style="background:' + (x.active ? PALETTE[x.id % PALETTE.length] : '#555') +
            '" title="' + esc(tip) + '">-' + x.percent + '% ' + esc(x.target) + '</span>';
    }

    function renderCal() {
        var first = new Date(calY, calM, 1);
        var lead = (first.getDay() + 6) % 7;                 // Monday = 0
        var days = new Date(calY, calM + 1, 0).getDate();
        byId('calTitle').textContent = first.toLocaleDateString('en-US', { month: 'long', year: 'numeric' });

        var html = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map(function (w) {
            return '<div class="cal-h">' + w + '</div>';
        }).join('');
        for (var i = 0; i < lead; i++) html += '<div class="cal-d empty"></div>';

        for (var d = 1; d <= days; d++) {
            var iso = calY + '-' + pad(calM + 1) + '-' + pad(d);
            var items = D.discounts.filter(function (x) { return x.start <= iso && iso <= x.end; });
            var chips = items.slice(0, 3).map(chip).join('');
            if (items.length > 3) chips += '<span class="cal-more">+' + (items.length - 3) + ' more</span>';
            html += '<div class="cal-d' + (iso === D.today ? ' today' : '') + '" data-date="' + iso + '">' +
                '<span class="cal-n">' + d + '</span>' + chips + '</div>';
        }
        byId('calGrid').innerHTML = html;
    }

    byId('calGrid').addEventListener('click', function (e) {
        var c = e.target.closest('.cal-chip');
        if (c) {
            var d = findDiscount(parseInt(c.getAttribute('data-id'), 10));
            if (d) openDiscount(d);
            return;
        }
        var cell = e.target.closest('.cal-d[data-date]');
        if (cell) openDiscount(null, { start: cell.getAttribute('data-date') });
    });
    byId('calPrev').addEventListener('click', function () { calM--; if (calM < 0) { calM = 11; calY--; } renderCal(); });
    byId('calNext').addEventListener('click', function () { calM++; if (calM > 11) { calM = 0; calY++; } renderCal(); });
    byId('calToday').addEventListener('click', function () { calY = todayDate.getFullYear(); calM = todayDate.getMonth(); renderCal(); });
    renderCal();
})();
