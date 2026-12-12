document.addEventListener('DOMContentLoaded', function () {
    // 1. Initialize AOS animations
    if (typeof AOS !== 'undefined') {
        AOS.init({
            duration: 680,
            once: true,
            offset: 55
        });
    }

    /* ============================================================
       NAVBAR SCROLL & ACTIVE LINK
       ============================================================ */
    window.addEventListener('scroll', function () {
        var nav = document.getElementById('nav');
        if (nav) nav.classList.toggle('scrolled', window.scrollY > 60);

        var btt = document.getElementById('btt');
        if (btt) btt.classList.toggle('show', window.scrollY > 300);

        document.querySelectorAll('section[id]').forEach(function (sec) {
            var top = sec.offsetTop - 110,
                bot = top + sec.offsetHeight;
            if (window.scrollY >= top && window.scrollY < bot) {
                document.querySelectorAll('.nav-link').forEach(function (l) {
                    l.classList.remove('active');
                });
                var lnk = document.querySelector('.nav-link[href="#' + sec.id + '"]');
                if (lnk) lnk.classList.add('active');
            }
        });
    });

    /* ============================================================
       INVENTORY POPUP MODAL LOGIC (Bulk Cost, Name, Stock Left)
       ============================================================ */
    var menuPop = document.getElementById('menuPop');
    var activeItemId = null;
    var activeRetailPrice = 0;
    var mpQty = 12;

    function toNum(val, fallback) {
        if (fallback === undefined) fallback = 0;
        var n = Number(String(val == null ? '' : val).trim().replace(',', '.'));
        return Number.isFinite(n) ? n : fallback;
    }

    function openMenuPop(card) {
        activeItemId = Number(card.getAttribute('data-id') || 0);
        activeRetailPrice = toNum(card.getAttribute('data-price'), 0);

        var img = card.getAttribute('data-img') || '';
        var brand = card.getAttribute('data-brand') || '';
        var title = card.getAttribute('data-title') || '';
        var cat = card.getAttribute('data-cat') || '';
        var rawBulk = card.getAttribute('data-bulk-price');
        var bulkCost = (rawBulk && rawBulk.toLowerCase() !== 'null' && rawBulk.toLowerCase() !== 'nan')
            ? toNum(rawBulk, 0).toFixed(2)
            : '0.00';
        var price = activeRetailPrice.toFixed(2);
        var stockLeft = card.getAttribute('data-stock') || '0';
        var desc = card.getAttribute('data-desc') || '';
        var tags = card.getAttribute('data-tags') || '';

        var mpImg = document.getElementById('mpImg');
        if (mpImg) {
            mpImg.setAttribute('src', img);
            mpImg.setAttribute('alt', title);
        }

        var mpCat = document.getElementById('mpCat');
        if (mpCat) mpCat.textContent = cat + (brand ? ' • ' + brand : '');

        var mpTitle = document.getElementById('mpTitle');
        if (mpTitle) mpTitle.textContent = title;

        var mpDesc = document.getElementById('mpDesc');
        if (mpDesc) mpDesc.textContent = desc;

        var mpPrice = document.getElementById('mpPrice');
        if (mpPrice) {
            mpPrice.innerHTML = '<strong>Current Bulk Cost:</strong> <span style="color:#28a745;">€' + bulkCost + '</span> ' +
                '<span style="margin-left:15px;color:#aaa;font-size:.9rem;">Retail: €' + price + '</span>';
        }

        var mpBulkCostLabel = document.getElementById('mpBulkCostLabel');
        if (mpBulkCostLabel) mpBulkCostLabel.textContent = '';

        var mpStockLeft = document.getElementById('mpStockLeft');
        if (mpStockLeft) {
            mpStockLeft.innerHTML = '<i class="fas fa-warehouse"></i> Amount Left: <span style="color:#f39c12;">' + stockLeft + '</span>';
        }

        var mpBulkPriceInput = document.getElementById('mpBulkPriceInput');
        if (mpBulkPriceInput) {
            mpBulkPriceInput.value = bulkCost;
        }

        var mpTags = document.getElementById('mpTags');
        if (mpTags) {
            mpTags.innerHTML = tags.split(',').filter(Boolean).map(function (t) {
                return '<span class="mptag">' + t.trim() + '</span>';
            }).join('');
        }

        mpQty = Math.max(0, Math.trunc(toNum(stockLeft, 12)));
        var mpQnum = document.getElementById('mpQnum');
        if (mpQnum) mpQnum.textContent = mpQty;

        var mpAddCart = document.getElementById('mpAddCart');
        if (mpAddCart) {
            mpAddCart.innerHTML = '<i class="fas fa-save"></i> Modify';
            mpAddCart.style.background = '';
            mpAddCart.disabled = false;
        }

        if (menuPop) {
            menuPop.classList.add('open');
            menuPop.style.display = 'flex';
            document.body.style.overflow = 'hidden';
        }
    }

    document.querySelectorAll('.mcard').forEach(function (card) {
        card.addEventListener('click', function () {
            openMenuPop(this);
        });
    });

    document.querySelectorAll('.madd').forEach(function (btn) {
        btn.addEventListener('click', function (e) {
            e.stopPropagation();
            var parentCard = this.closest('.mcard');
            if (parentCard) openMenuPop(parentCard);
        });
    });

    var mpClose = document.getElementById('mpClose');
    if (mpClose) {
        mpClose.addEventListener('click', closeMenuPop);
    }

    if (menuPop) {
        menuPop.addEventListener('click', function (e) {
            if (e.target === this) closeMenuPop();
        });
    }

    function closeMenuPop() {
        if (menuPop) {
            menuPop.classList.remove('open');
            menuPop.style.display = 'none';
            document.body.style.overflow = '';
        }
    }

    var mpPlus = document.getElementById('mpPlus');
    var mpMinus = document.getElementById('mpMinus');
    var mpQnum = document.getElementById('mpQnum');

    if (mpPlus) {
        mpPlus.addEventListener('click', function () {
            mpQty++;
            if (mpQnum) mpQnum.textContent = mpQty;
        });
    }

    if (mpMinus) {
        mpMinus.addEventListener('click', function () {
            if (mpQty > 0) {
                mpQty--;
                if (mpQnum) mpQnum.textContent = mpQty;
            }
        });
    }

    // Save Bulk Price (and stock) to database via HomeProvider/ModifyItem
    var mpAddCart = document.getElementById('mpAddCart');
    if (mpAddCart) {
        mpAddCart.addEventListener('click', async function () {
            if (!activeItemId) return;

            var bulkInputEl = document.getElementById('mpBulkPriceInput');
            var updatedBulkPrice = Math.max(0, toNum(bulkInputEl ? bulkInputEl.value : 0, 0));
            var updatedQuantity = Math.max(0, Math.trunc(toNum(mpQnum ? mpQnum.textContent : mpQty, 0)));

            var btn = this;
            btn.disabled = true;

            try {
                var res = await fetch('/HomeProvider/ModifyItem', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        id: activeItemId,
                        kaina: activeRetailPrice,
                        didmenineKaina: updatedBulkPrice,
                        likutis: updatedQuantity
                    })
                });

                if (!res.ok) {
                    var err = await res.json().catch(function () { return {}; });
                    alert(err.message || 'Failed to update bulk price.');
                    btn.disabled = false;
                    return;
                }

                btn.innerHTML = '<i class="fas fa-check"></i> Updated Inventory!';
                btn.style.background = 'linear-gradient(135deg,#28a745,#1e7e34)';

                setTimeout(function () {
                    location.reload();
                }, 500);
            } catch (ex) {
                console.error('Error updating bulk price:', ex);
                alert('Network error while updating bulk price.');
                btn.disabled = false;
            }
        });
    }

    /* ============================================================
       RECURRING ORDER POPUP MODAL LOGIC
       ============================================================ */
    var recurringPop = document.getElementById('recurringOrderPop');
    var openRecurringBtn = document.getElementById('openRecurringBtn');
    var recurringClose = document.getElementById('recurringClose');
    var recurringOrderForm = document.getElementById('recurringOrderForm');
    var isSchedulingRecurring = false;

    if (openRecurringBtn && recurringPop) {
        openRecurringBtn.addEventListener('click', function () {
            recurringPop.style.display = 'flex';
            document.body.style.overflow = 'hidden';
        });
    }

    if (recurringClose && recurringPop) {
        recurringClose.addEventListener('click', function () {
            closeRecurringModal();
        });
    }

    if (recurringPop) {
        recurringPop.addEventListener('click', function (e) {
            if (e.target === this) {
                closeRecurringModal();
            }
        });
    }

    function closeRecurringModal() {
        if (recurringPop) {
            recurringPop.style.display = 'none';
            document.body.style.overflow = '';
        }
    }

    if (recurringOrderForm) {
        recurringOrderForm.addEventListener('submit', async function (e) {
            e.preventDefault();
            if (isSchedulingRecurring) return;

            var months = Math.max(1, Math.trunc(toNum(document.getElementById('recMonthsInput').value, 1)));
            var selectedItems = [];

            var itemRows = recurringPop.querySelectorAll('.d-flex.align-items-center.justify-content-between');
            itemRows.forEach(function (row) {
                var checkbox = row.querySelector('.rec-item-check');
                var qtyInput = row.querySelector('.rec-qty');
                if (checkbox && checkbox.checked) {
                    selectedItems.push({
                        prekeId: Number(checkbox.getAttribute('data-id')),
                        kiekis: Math.max(1, Math.trunc(toNum(qtyInput ? qtyInput.value : 1, 1)))
                    });
                }
            });

            if (selectedItems.length === 0) {
                alert('Please select at least one item for the recurring order.');
                return;
            }

            isSchedulingRecurring = true;
            var submitBtn = document.getElementById('acceptRecurringBtn');
            if (submitBtn) submitBtn.disabled = true;

            try {
                var res = await fetch('/HomeProvider/ScheduleRecurring', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        everyMonths: months,
                        items: selectedItems
                    })
                });

                if (res.ok) {
                    if (submitBtn) {
                        submitBtn.innerHTML = '<i class="fas fa-check me-2"></i> Recurring Order Scheduled!';
                        submitBtn.style.background = '#28a745';
                        submitBtn.style.borderColor = '#28a745';
                    }
                    setTimeout(function () {
                        location.reload();
                    }, 700);
                    return;
                }
            } finally {
                isSchedulingRecurring = false;
                if (submitBtn) submitBtn.disabled = false;
            }
        });
    }

    /* ============================================================
       ADD NEW PRODUCT MODAL LOGIC
       ============================================================ */
    var addProductPop = document.getElementById('addProductPop');
    var openAddProductBtn = document.getElementById('openAddProductBtn');
    var addProductClose = document.getElementById('addProductClose');
    var addProductForm = document.getElementById('addProductForm');
    var isAddingProduct = false;

    if (openAddProductBtn && addProductPop) {
        openAddProductBtn.addEventListener('click', function () {
            addProductPop.style.display = 'flex';
            document.body.style.overflow = 'hidden';
        });
    }

    if (addProductClose && addProductPop) {
        addProductClose.addEventListener('click', function () {
            closeAddProductModal();
        });
    }

    if (addProductPop) {
        addProductPop.addEventListener('click', function (e) {
            if (e.target === this) {
                closeAddProductModal();
            }
        });
    }

    function closeAddProductModal() {
        if (addProductPop) {
            addProductPop.style.display = 'none';
            document.body.style.overflow = '';
        }
    }

    if (addProductForm) {
        addProductForm.addEventListener('submit', async function (e) {
            e.preventDefault();
            if (isAddingProduct) return;

            isAddingProduct = true;
            var submitBtn = addProductForm.querySelector('button[type="submit"]');
            if (submitBtn) submitBtn.disabled = true;

            try {
                var payload = {
                    pavadinimas: document.getElementById('newPavadinimas').value,
                    kategorijaId: Number(document.getElementById('newKategorijaId').value),
                    kaina: toNum(document.getElementById('newKaina').value, 0),
                    didmenineKaina: toNum(document.getElementById('newDidmenineKaina').value, 0),
                    turis: toNum(document.getElementById('newTuris').value, 0.75),
                    likutis: Math.max(0, Math.trunc(toNum(document.getElementById('newLikutis').value, 0))),
                    aprasymas: document.getElementById('newAprasymas').value
                };

                var res = await fetch('/HomeProvider/AddProduct', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(payload)
                });

                if (res.ok) {
                    if (submitBtn) {
                        submitBtn.innerHTML = '<i class="fas fa-check me-2"></i> Item Added Successfully!';
                        submitBtn.style.background = '#28a745';
                    }
                    setTimeout(function () {
                        location.reload();
                    }, 700);
                    return;
                }
            } finally {
                isAddingProduct = false;
                if (submitBtn) submitBtn.disabled = false;
            }
        });
    }

    /* ============================================================
       CATALOG FILTERING LOGIC
       ============================================================ */
    function filterMenu(cat) {
        document.querySelectorAll('.filtbtn').forEach(function (b) {
            b.classList.toggle('active', b.getAttribute('data-f') === cat);
        });

        document.querySelectorAll('.mwrap').forEach(function (w) {
            var c = w.getAttribute('data-c');
            if (cat === 'all' || c === cat) {
                w.classList.remove('gone');
                w.style.opacity = '0';
                w.style.transform = 'translateY(16px)';
                setTimeout(function () {
                    w.style.transition = 'opacity .38s,transform .38s';
                    w.style.opacity = '1';
                    w.style.transform = 'translateY(0)';
                }, 60);
            } else {
                w.classList.add('gone');
            }
        });
    }

    document.querySelectorAll('.filtbtn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            filterMenu(this.getAttribute('data-f'));
        });
    });

    /* ============================================================
       GLOBAL ESC KEY LISTENER
       ============================================================ */
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') {
            closeMenuPop();
        }
    });
});