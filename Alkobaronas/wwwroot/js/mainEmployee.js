/* ==========================================================================
   Employee page logic: inventory modals, promotions modal + calendar.
   Data comes from the database through window.PROVIDER (see Employee/Index.cshtml).
   ========================================================================== */
(function () {
    'use strict';

    var D = window.PROVIDER || { today: '', products: [], discounts: [] };

    /* ---------- small helpers ---------- */
    function byId(id) { return document.getElementById(id); }
    function pad(n) { return String(n).padStart(2, '0'); }
    function fmt(d) { return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()); }
    function parse(iso) { return new Date(iso + 'T00:00:00'); }
    function addDays(iso, n) { var d = parse(iso); d.setDate(d.getDate() + n); return fmt(d); }
    function nice(iso) { return parse(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }); }
    function esc(s) {
        return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }
    function findProduct(id) { return D.products.find(function (p) { return p.id === id; }); }
    function findDiscount(id) { return D.discounts.find(function (x) { return x.id === id; }); }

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

    /* ---------- category filter ---------- */
    document.querySelectorAll('.filtbtn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var f = this.getAttribute('data-f'), self = this;
            document.querySelectorAll('.filtbtn').forEach(function (b) { b.classList.toggle('active', b === self); });
            document.querySelectorAll('.mwrap').forEach(function (w) {
                var show = f === 'all' ||
                    (f === 'sale' ? w.getAttribute('data-sale') === '1' : w.getAttribute('data-c') === f);
                w.classList.toggle('gone', !show);
            });
        });
    });

    /* ==========================================================================
       PRODUCT MODAL (add + edit + delete)
       ========================================================================== */
    var pPop = byId('productPop'), pForm = byId('productForm'), pf = pForm.elements;

    function openProduct(p) {
        var edit = !!p;
        pForm.reset();
        pForm.action = edit ? pForm.getAttribute('data-update-url') : pForm.getAttribute('data-create-url');
        byId('productTitle').innerHTML = edit
            ? '<i class="fas fa-edit text-warning me-2"></i> Edit Product'
            : '<i class="fas fa-plus-circle text-success me-2"></i> Add New Product';
        pf['Id'].value = edit ? p.id : 0;

        var prev = byId('pImgPrev');
        prev.style.display = 'none';

        if (edit) {
            pf['Name'].value = p.name;
            pf['Brand'].value = p.brand || '';
            pf['CategoryId'].value = p.categoryId;
            pf['BulkCost'].value = p.bulkCost;
            pf['RetailPrice'].value = p.retailPrice;
            pf['Stock'].value = p.stock;
            pf['Unit'].value = p.unit || 'cases';
            pf['Volume'].value = p.volume || '';
            pf['Abv'].value = p.abv || '';
            pf['Description'].value = p.description || '';
            pf['Tags'].value = p.tags || '';
            pf['ImageUrl'].value = p.imageUrl || '';
            if (p.imageUrl) { prev.src = p.imageUrl; prev.style.display = 'block'; }
            byId('deleteProductForm').elements['id'].value = p.id;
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

    byId('pAddPromo').addEventListener('click', function () {
        var id = parseInt(pForm.dataset.productId, 10);
        closeModals();
        openDiscount(null, { type: 'product', productId: id });
    });

    /* ==========================================================================
       PROMOTION MODAL (add + edit + delete) with live schedule overview
       ========================================================================== */
    var dPop = byId('discountPop'), dForm = byId('discountForm'), df = dForm.elements;

    function curType() { return dForm.querySelector('input[name="TargetType"]:checked').value; }

    function setType(t) {
        dForm.querySelector('input[name="TargetType"][value="' + t + '"]').checked = true;
        byId('dProductWrap').style.display = t === 'product' ? '' : 'none';
        byId('dCategoryWrap').style.display = t === 'category' ? '' : 'none';
        df['ProductId'].required = (t === 'product');
        df['CategoryId'].required = (t === 'category');
    }

    function openDiscount(d, preset) {
        var edit = !!d;
        preset = preset || {};
        dForm.reset();
        dForm.action = edit ? dForm.getAttribute('data-update-url') : dForm.getAttribute('data-create-url');
        byId('discountTitle').innerHTML = edit
            ? '<i class="fas fa-edit text-warning me-2"></i> Edit Promotion'
            : '<i class="fas fa-percent text-warning me-2"></i> New Promotion';
        df['Id'].value = edit ? d.id : 0;

        setType(edit ? (d.productId ? 'product' : 'category') : (preset.type || 'product'));

        var start = edit ? d.start : (preset.start || D.today);
        df['StartDate'].value = start;
        df['EndDate'].value = edit ? d.end : addDays(start, 7);
        df['EndDate'].min = start;

        if (edit) {
            df['Name'].value = d.name;
            df['Percentage'].value = d.percent;
            if (d.productId) df['ProductId'].value = d.productId; else df['CategoryId'].value = d.categoryId;
        } else {
            if (preset.productId) df['ProductId'].value = preset.productId;
            if (preset.categoryId) df['CategoryId'].value = preset.categoryId;
        }

        var del = byId('deleteDiscountForm');
        del.style.display = edit ? '' : 'none';
        if (edit) del.elements['id'].value = d.id;

        refreshSchedule();
        openModal(dPop);
    }

    /* Which existing promotions touch the product/category being edited, and do the chosen dates clash? */
    function refreshSchedule() {
        var t = curType();
        var pid = parseInt(df['ProductId'].value, 10) || 0;
        var cid = parseInt(df['CategoryId'].value, 10) || 0;
        var selfId = parseInt(df['Id'].value, 10) || 0;
        var s = df['StartDate'].value, e = df['EndDate'].value;

        var prod = t === 'product' ? findProduct(pid) : null;
        var catOfProduct = prod ? prod.categoryId : 0;

        var related = D.discounts.filter(function (x) {
            if (x.id === selfId) return false;
            if (t === 'product') return x.productId === pid || (x.categoryId && x.categoryId === catOfProduct);
            var xp = x.productId ? findProduct(x.productId) : null;
            return x.categoryId === cid || (xp && xp.categoryId === cid);
        });

        var blocked = false;
        var rows = related.map(function (x) {
            var same = t === 'product' ? x.productId === pid : x.categoryId === cid;
            var clash = !!(s && e && x.start <= e && x.end >= s);
            if (clash && same) blocked = true;
            var note = clash ? (same ? ' &mdash; overlaps these dates (not allowed)' : ' &mdash; overlaps, the higher % wins') : '';
            return '<div class="sched-i ' + (clash ? (same ? 'bad' : 'warn') : '') + '">' +
                '<strong>' + esc(x.name) + '</strong> &middot; ' + esc(x.target) + ' &middot; -' + x.percent + '%<br>' +
                '<small>' + nice(x.start) + ' &rarr; ' + nice(x.end) + note + '</small></div>';
        });

        byId('discSchedule').innerHTML = rows.length
            ? '<div class="sched-t">Promotions already scheduled for this selection:</div>' + rows.join('')
            : '<span class="sched-ok"><i class="fas fa-check-circle"></i> No other promotions scheduled for this selection.</span>';
        dForm.dataset.blocked = blocked ? '1' : '';
    }

    ['ProductId', 'CategoryId'].forEach(function (n) { df[n].addEventListener('change', refreshSchedule); });
    dForm.querySelectorAll('input[name="TargetType"]').forEach(function (r) {
        r.addEventListener('change', function () { setType(curType()); refreshSchedule(); });
    });
    df['StartDate'].addEventListener('change', function () {
        df['EndDate'].min = df['StartDate'].value;
        if (df['EndDate'].value && df['EndDate'].value < df['StartDate'].value) df['EndDate'].value = df['StartDate'].value;
        refreshSchedule();
    });
    df['EndDate'].addEventListener('change', refreshSchedule);

    dForm.addEventListener('submit', function (e) {
        refreshSchedule();
        if (dForm.dataset.blocked === '1') {
            e.preventDefault();
            alert('This product/category already has a promotion on some of these days. Pick other dates, or edit the existing promotion.');
        }
    });

    ['openDiscountBtn', 'openDiscountBtn2'].forEach(function (id) {
        byId(id).addEventListener('click', function () { openDiscount(null); });
    });
    document.querySelectorAll('.btn-edit-discount').forEach(function (b) {
        b.addEventListener('click', function () {
            var d = findDiscount(parseInt(b.getAttribute('data-id'), 10));
            if (d) openDiscount(d);
        });
    });

    /* ==========================================================================
       PROMOTIONS CALENDAR (month grid, Monday first)
       ========================================================================== */
    var PALETTE = ['#e8281a', '#2e86de', '#27ae60', '#8e44ad', '#e67e22', '#16a085', '#c0392b', '#2c3e50'];
    var todayDate = parse(D.today || fmt(new Date()));
    var calY = todayDate.getFullYear(), calM = todayDate.getMonth();

    function chip(x) {
        var tip = x.name + ' - ' + x.target + ' - -' + x.percent + '% - ' + nice(x.start) + ' to ' + nice(x.end);
        return '<span class="cal-chip" data-id="' + x.id + '" style="background:' + PALETTE[x.id % PALETTE.length] +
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
