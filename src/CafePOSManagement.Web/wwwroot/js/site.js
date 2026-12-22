"use strict";
window.addEventListener("pageshow", event => {
    if (event.persisted) window.location.reload();
});
{
    const sidebar = document.querySelector("#app-sidebar");
    const toggle = document.querySelector("[data-sidebar-toggle]");
    const desktop = window.matchMedia("(min-width: 1181px)");
    const setOpen = open => {
        if (!sidebar || !toggle) return;
        document.body.classList.toggle("sidebar-open", open);
        toggle.setAttribute("aria-expanded", String(open));
        if (open) sidebar.querySelector("[data-sidebar-close]")?.focus();
    };
    toggle?.addEventListener("click", () => setOpen(!document.body.classList.contains("sidebar-open")));
    document.querySelectorAll("[data-sidebar-close]").forEach(button => button.addEventListener("click", () => {
        setOpen(false);
        toggle?.focus();
    }));
    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && document.body.classList.contains("sidebar-open")) {
            setOpen(false);
            toggle?.focus();
        }
    });
    desktop.addEventListener("change", event => { if (event.matches) setOpen(false); });
}
document.querySelectorAll("[data-image-fallback]").forEach(image => {
    image.addEventListener("error", () => {
        if (!image.src.endsWith("/images/product-fallback.svg")) image.src = "/images/product-fallback.svg";
    });
});
const imageInput = document.querySelector("[data-image-preview-input]");
imageInput?.addEventListener("input", () => {
    const preview = document.querySelector("[data-image-preview]");
    preview.src = imageInput.value.trim() || preview.dataset.originalSrc;
});
document.querySelectorAll("[data-management-modal]").forEach(dialog => {
    dialog.addEventListener("hidden.bs.modal", () => window.location.assign(dialog.dataset.returnUrl));
    bootstrap.Modal.getOrCreateInstance(dialog).show();
});
document.querySelectorAll("[data-disable-on-submit]").forEach(form => {
    form.addEventListener("submit", () => {
        if (!form.checkValidity()) return;
        const button = form.querySelector("button[type=submit]");
        button.disabled = true;
        button.textContent = button.dataset.savingLabel || "Đang lưu...";
    });
});
{
    const clocks = document.querySelectorAll("[data-local-clock]");
    if (clocks.length) {
        const formatter = new Intl.DateTimeFormat("vi-VN", {
            timeZone: "Asia/Ho_Chi_Minh", day: "2-digit", month: "2-digit",
            year: "numeric", hour: "2-digit", minute: "2-digit", hour12: false
        });
        const updateClock = () => {
            const now = new Date();
            clocks.forEach(clock => { clock.dateTime = now.toISOString(); clock.textContent = formatter.format(now); });
        };
        updateClock();
        window.setInterval(updateClock, 30_000);
    }
}
{
    const urlParams = new URLSearchParams(window.location.search);
    const tabParam = urlParams.get("tab");
    const hash = window.location.hash;
    const tabTarget = tabParam ? `#tab-${tabParam}` : (hash || null);
    if (tabTarget) {
        const triggerEl = document.querySelector(`[data-bs-target="${tabTarget}"]`);
        if (triggerEl) {
            const tab = bootstrap.Tab.getOrCreateInstance(triggerEl);
            tab.show();
        }
    }
}
document.querySelectorAll("[data-password-toggle]").forEach(toggleBtn => {
    toggleBtn.addEventListener("click", () => {
        const targetInput = document.querySelector(toggleBtn.dataset.passwordToggle);
        if (!targetInput) return;
        const isPassword = targetInput.type === "password";
        targetInput.type = isPassword ? "text" : "password";
        toggleBtn.setAttribute("aria-label", isPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu");
        const eyeIcon = toggleBtn.querySelector(".icon-eye");
        const eyeOffIcon = toggleBtn.querySelector(".icon-eye-off");
        if (eyeIcon && eyeOffIcon) {
            eyeIcon.hidden = isPassword;
            eyeOffIcon.hidden = !isPassword;
        }
    });
});
{
    const notifRoot = document.querySelector("#global-notif");
    if (notifRoot) {
        const trigger = notifRoot.querySelector("#notif-toggle");
        const badge = notifRoot.querySelector("#notif-badge");
        const redNote = notifRoot.querySelector("#notif-red-note");
        const panelTitle = notifRoot.querySelector("#notif-panel-title");
        const updatedAt = notifRoot.querySelector("#notif-updated-at");
        const banner = notifRoot.querySelector("#notif-critical-banner");
        const body = notifRoot.querySelector("#notif-body");
        const refreshBtn = notifRoot.querySelector("#notif-refresh");
        const summaryUrl = notifRoot.dataset.summaryUrl;

        const escapeHtml = value => String(value ?? "")
            .replaceAll("&", "&amp;")
            .replaceAll("<", "&lt;")
            .replaceAll(">", "&gt;")
            .replaceAll('"', "&quot;")
            .replaceAll("'", "&#039;");

        const fmtQty = value => {
            const num = Number(value) || 0;
            return Number.isInteger(num)
                ? new Intl.NumberFormat("vi-VN").format(num)
                : new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 2 }).format(num);
        };

        const fmtMoney = value => new Intl.NumberFormat("vi-VN").format(Math.round(Number(value) || 0)) + " ₫";

        function renderSummary(data) {
            const overdueCount = Number(data.overdueOrderCount) || 0;
            const lowCount = Number(data.lowStockCount) || 0;
            const outCount = Number(data.outOfStockCount) || 0;
            const kioskCount = Number(data.kioskPendingCount) || 0;
            const missingCount = Number(data.missingRecipeCount) || 0;
            const canceledCount = Number(data.canceledTodayCount) || 0;
            const criticalCount = Number(data.criticalCount) || (overdueCount + lowCount);
            const totalAlerts = Number(data.totalAlerts) || 0;

            updatedAt.textContent = `Cập nhật lúc ${data.updatedAt || "--:--"} · Chỉ báo cảnh báo quan trọng`;
            if (panelTitle) panelTitle.textContent = `Thông báo quan trọng (${totalAlerts})`;

            // Luôn hiển thị số thông báo trên chuông
            badge.hidden = false;
            badge.textContent = totalAlerts > 99 ? "99+" : String(totalAlerts);
            badge.setAttribute("aria-label", `${totalAlerts} thông báo`);
            badge.classList.remove("is-zero", "is-warning", "is-critical");
            if (criticalCount > 0) badge.classList.add("is-critical");
            else if (totalAlerts > 0) badge.classList.add("is-warning");
            else badge.classList.add("is-zero");

            // Ghi chú đỏ nổi bật trên nút chuông khi có BÁO ĐỘNG ĐỎ
            if (criticalCount > 0) {
                trigger.classList.add("has-critical");
                redNote.hidden = false;
                const noteParts = [];
                if (overdueCount > 0) noteParts.push(`${overdueCount} đơn trễ >20p`);
                if (lowCount > 0) noteParts.push(outCount > 0 ? `${outCount} NL hết · ${lowCount} sắp hết` : `${lowCount} NL báo động đỏ`);
                redNote.textContent = noteParts.join(" · ");

                banner.hidden = false;
                const bannerParts = [];
                if (overdueCount > 0) {
                    bannerParts.push(`<strong>${overdueCount} đơn hàng</strong> đã quá 20 phút chưa giao/chưa hoàn thành.`);
                }
                if (lowCount > 0) {
                    const names = (data.lowStock || []).slice(0, 3).map(i => escapeHtml(i.name)).join(", ");
                    const more = lowCount > 3 ? ` và ${lowCount - 3} loại khác` : "";
                    bannerParts.push(`<strong>${lowCount} nguyên liệu</strong> báo động đỏ sắp hết/hết hàng (${names}${more}).`);
                }
                const links = [];
                if (overdueCount > 0) links.push('<a href="/ActiveOrders">Xử lý đơn ngay →</a>');
                if (lowCount > 0 && data.isManager) links.push('<a href="/Ingredients">Nhập kho ngay →</a>');
                banner.innerHTML = `<strong>BÁO ĐỘNG ĐỎ:</strong> ${bannerParts.join(" ")}${links.length ? " " + links.join(" · ") : ""}`;
            } else {
                trigger.classList.remove("has-critical");
                redNote.hidden = true;
                redNote.textContent = "";
                banner.hidden = true;
                banner.innerHTML = "";
            }

            const sections = [];

            // 1. BÁO ĐỘNG ĐỎ: Đơn hàng quá 20 phút chưa giao
            if (overdueCount > 0) {
                const overdueHtml = (data.overdueOrders || []).map(order => `
                    <a class="notif-item is-danger" href="/OrderDetail/${encodeURIComponent(order.id)}">
                        <div>
                            <strong>Đơn ${escapeHtml(order.orderNumber)} · ${escapeHtml(order.orderTypeText)} (${escapeHtml(order.channel)})</strong>
                            <small>${escapeHtml(order.status)} · Tạo lúc ${escapeHtml(order.createdAtText)} · ${fmtMoney(order.total)}</small>
                        </div>
                        <span class="notif-item-meta">${escapeHtml(order.elapsedText)}</span>
                    </a>`).join("");
                sections.push(`<div class="notif-section"><div class="notif-section-title is-danger">Đơn quá 20 phút chưa giao (${overdueCount})</div>${overdueHtml}</div>`);
            }

            // 2. BÁO ĐỘNG ĐỎ: Nguyên liệu sắp hết / hết hàng (KHÔNG spam trừ kho từng ly)
            if (lowCount > 0) {
                const itemsHtml = (data.lowStock || []).map(item => {
                    const href = data.isManager ? "/Ingredients" : "#";
                    const tag = item.isOutOfStock ? "HẾT HÀNG" : "BÁO ĐỘNG ĐỎ";
                    return `<a class="notif-item is-danger" href="${href}">
                        <div>
                            <strong>${escapeHtml(item.name)} (${escapeHtml(item.code)})</strong>
                            <small>Ngưỡng tối thiểu: ${fmtQty(item.minThreshold)} ${escapeHtml(item.unit)}</small>
                        </div>
                        <span class="notif-item-meta">${tag}<br/>Còn ${fmtQty(item.stockQuantity)} ${escapeHtml(item.unit)}</span>
                    </a>`;
                }).join("");
                sections.push(`<div class="notif-section"><div class="notif-section-title is-danger">Nguyên liệu báo động đỏ (${lowCount})</div>${itemsHtml}</div>`);
            }

            // 3. CẦN CHÚ Ý: Đơn Kiosk khách tự đặt mới đang chờ pha chế
            if (kioskCount > 0) {
                const kioskHtml = (data.kioskPendingOrders || []).map(order => `
                    <a class="notif-item is-warning" href="/OrderDetail/${encodeURIComponent(order.id)}">
                        <div>
                            <strong>Đơn Kiosk ${escapeHtml(order.orderNumber)} · ${escapeHtml(order.orderTypeText)}</strong>
                            <small>${escapeHtml(order.status)} · ${escapeHtml(order.createdAtText)} · ${fmtMoney(order.total)}</small>
                        </div>
                        <span class="notif-item-meta">${escapeHtml(order.elapsedText)}</span>
                    </a>`).join("");
                sections.push(`<div class="notif-section"><div class="notif-section-title">Đơn Kiosk mới chờ pha chế (${kioskCount})</div>${kioskHtml}</div>`);
            }

            // 4. Quản lý: Món đang bán chưa cấu hình công thức
            if (data.isManager && missingCount > 0) {
                const missHtml = (data.missingRecipes || []).map(p => `
                    <a class="notif-item is-warning" href="/Recipes/Manage?productId=${encodeURIComponent(p.id)}">
                        <div>
                            <strong>${escapeHtml(p.name)}</strong>
                            <small>Mã món: ${escapeHtml(p.id)} · Chưa có công thức trừ kho</small>
                        </div>
                        <span class="notif-item-meta">Cấu hình →</span>
                    </a>`).join("");
                sections.push(`<div class="notif-section"><div class="notif-section-title">Món chưa có công thức (${missingCount})</div>${missHtml}</div>`);
            }

            // 5. Quản lý: Đơn bị hủy trong hôm nay
            if (data.isManager && canceledCount > 0) {
                const cancelHtml = (data.canceledToday || []).map(order => `
                    <a class="notif-item" href="/OrderDetail/${encodeURIComponent(order.id)}">
                        <div>
                            <strong>Đơn ${escapeHtml(order.orderNumber)} bị hủy</strong>
                            <small>${escapeHtml(order.status)} · Lúc ${escapeHtml(order.createdAtText)}</small>
                        </div>
                        <span class="notif-item-meta">${fmtMoney(order.total)}</span>
                    </a>`).join("");
                sections.push(`<div class="notif-section"><div class="notif-section-title">Đơn bị hủy hôm nay (${canceledCount})</div>${cancelHtml}</div>`);
            }

            body.innerHTML = sections.length > 0
                ? sections.join("")
                : '<p class="notif-empty">Không có cảnh báo quan trọng nào. Kho nguyên liệu và đơn hàng đều ổn định.</p>';
        }

        let loadingNotif = false;
        async function loadNotifications() {
            if (!summaryUrl || loadingNotif) return;
            loadingNotif = true;
            try {
                const res = await fetch(summaryUrl, { headers: { "Accept": "application/json" }, cache: "no-store" });
                if (!res.ok) return;
                const data = await res.json();
                renderSummary(data);
            } catch {
                updatedAt.textContent = "Chưa tải được thông báo";
            } finally {
                loadingNotif = false;
            }
        }

        refreshBtn?.addEventListener("click", loadNotifications);
        trigger?.addEventListener("show.bs.dropdown", loadNotifications);
        window.addEventListener("cafepos:notifications-refresh", loadNotifications);
        loadNotifications();
        window.setInterval(loadNotifications, 30_000);
    }
}
