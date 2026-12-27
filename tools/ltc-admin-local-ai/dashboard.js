(() => {
    "use strict";
    const insights = document.querySelector("#aiInsightList");
    if (!insights || document.querySelector("#ltcLocalAnalysis")) return;

    const form = document.createElement("form");
    form.id = "ltcLocalAnalysis";
    form.className = "card";
    const label = document.createElement("label");
    label.htmlFor = "ltcLocalQuestion";
    label.textContent = "詢問地端 AI";
    const question = document.createElement("textarea");
    question.id = label.htmlFor;
    question.rows = 3;
    question.style.display = "block";
    question.style.width = "100%";
    question.maxLength = 400;
    question.required = true;
    question.placeholder = "例如：目前完成遊戲和待追蹤警示各有幾筆？";
    const button = document.createElement("button");
    button.type = "submit";
    button.textContent = "分析";
    const status = document.createElement("p");
    status.setAttribute("role", "status");
    status.style.whiteSpace = "pre-wrap";
    form.append(label, question, button, status);
    insights.before(form);

    const count = (value) => Number.isSafeInteger(value) && value >= 0 ? value : null;
    form.addEventListener("submit", async (event) => {
        event.preventDefault();
        if (button.disabled || !question.value.trim()) return;
        const institution = document.querySelector("#institutionFilter");
        if (institution && institution.selectedIndex !== 0) {
            status.textContent = "請切換至「全部機構」後再分析營運摘要。";
            return;
        }
        button.disabled = true;
        status.textContent = "正在讀取後台營運摘要…";
        try {
            const response = await fetch("/api/v1/admin/overview", {
                credentials: "same-origin", redirect: "error", cache: "no-store",
                signal: AbortSignal.timeout(15000)
            });
            if (!response.ok) throw new Error(response.status === 401 || response.status === 403
                ? "請重新登入 Google 管理員帳號。" : "暫時無法讀取後台營運摘要。");
            const data = await response.json();
            const completed = count(data.completedSessions);
            const alerts = count(data.activeAlerts);
            if (completed === null || alerts === null) throw new Error("後台摘要缺少必要欄位。");
            const overview = {
                completed, alerts, today: count(data.todaySessions), online: count(data.onlineUsers),
                trend: Array.isArray(data.weeklyTrend) ? data.weeklyTrend.slice(0, 7).map(point => ({
                    date: typeof point?.date === "string" && /^(?:\d{2}\/\d{2}|\d{4}-\d{2}-\d{2})$/.test(point.date) ? point.date : null,
                    sessions: count(point?.sessions),
                    score: Number.isFinite(point?.score) && point.score >= 0 && point.score <= 100 ? point.score : null
                })) : []
            };
            const totals = "後台即時數字\n完成遊戲紀錄 " + completed + " 筆｜待追蹤警示 " + alerts + " 筆";
            status.textContent = totals + "\n\n地端模型分析中…";
            const local = await fetch("http://127.0.0.1:11435/analyze", {
                method: "POST", credentials: "omit", redirect: "error",
                headers: { "Content-Type": "application/json" },
                signal: AbortSignal.timeout(120000),
                body: JSON.stringify({ question: question.value.trim(), overview })
            }).catch(() => { throw new Error("無法連線至本機分析服務。請確認服務已啟動，並允許此網站存取本機網路。"); });
            const result = await local.json();
            if (!local.ok || typeof result.answer !== "string") {
                throw new Error(result.error || "本機模型暫時無法回答。");
            }
            status.textContent = totals + "\n\nAI 回覆\n" + result.answer;
        } catch (error) {
            status.textContent = error.message;
        } finally {
            button.disabled = false;
        }
    });
})();
