const AdminOrigin = "https://staging-hello-8shi.encr.app";
const LocalChat = "http://127.0.0.1:11434/api/chat";

// 在後台分頁內使用既有登入 Cookie。回傳值只包含允許交給模型的彙總欄位。
async function readOverview() {
    if (location.origin !== "https://staging-hello-8shi.encr.app" ||
        location.pathname !== "/admin/dashboard") {
        return { error: "請先用 Google 管理員帳號登入 LTC 後台。" };
    }
    try {
        const institution = document.querySelector("#institutionFilter");
        if (institution && institution.selectedIndex !== 0) {
            return { error: "請將機構篩選切換為「全部機構」，再分析整體營運摘要。" };
        }
        const response = await fetch("/api/v1/admin/overview", {
            credentials: "same-origin", cache: "no-store", redirect: "error",
            signal: AbortSignal.timeout(15000)
        });
        if (!response.ok) return { error: response.status === 401 || response.status === 403
            ? "管理員登入已失效或權限不足。" : "後台摘要暫時無法讀取。" };
        const overview = await response.json();
        const number = value => Number.isFinite(value) ? value : null;
        const completed = number(overview.completedSessions);
        const alerts = number(overview.activeAlerts);
        if (completed === null || alerts === null) return { error: "後台摘要格式與目前版本不相容。" };
        return {
            completedSessions: completed,
            todaySessions: number(overview.todaySessions),
            onlineUsers: number(overview.onlineUsers),
            activeAlerts: alerts,
            weeklyTrend: Array.isArray(overview.weeklyTrend) ? overview.weeklyTrend.slice(0, 7).map(point => ({
                date: typeof point?.date === "string" && /^(?:\d{2}\/\d{2}|\d{4}-\d{2}-\d{2})$/.test(point.date) ? point.date : null,
                sessions: number(point?.sessions),
                score: number(point?.score)
            })) : []
        };
    } catch {
        return { error: "無法連線至唯讀後台摘要，請確認登入狀態後重試。" };
    }
}

async function askLocalModel(question, overview) {
    // 用有單位的資料交給模型，避免把遊戲場次誤解為時數。
    const facts = {
        完成遊戲紀錄: overview.completedSessions + " 筆",
        待追蹤警示: overview.activeAlerts + " 筆",
        今日新增: overview.todaySessions === null ? "無資料" : overview.todaySessions + " 筆",
        目前在線: overview.onlineUsers === null ? "無資料" : overview.onlineUsers + " 人",
        日期趨勢: overview.weeklyTrend.map(({ date, sessions, score }) => ({
            日期: date, 完成場次: sessions, 平均分數: score
        }))
    };
    const response = await fetch(LocalChat, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        redirect: "error",
        signal: AbortSignal.timeout(120000),
        body: JSON.stringify({
            model: "gemma3:4b",
            stream: false,
            options: { temperature: 0, num_ctx: 4096, num_predict: 350 },
            messages: [
                { role: "system", content: "你是 LTC 後台助理。使用臺灣繁體中文，僅根據提供的營運資料回答。兩句之內回答問題，使用欄位名稱和原始單位。日期趨勢的完成場次單位是場，平均分數單位是分。缺資料時明說，不猜測、不提供醫療判斷。" },
                { role: "user", content: JSON.stringify({ 問題: question, 營運資料: facts }) }
            ]
        })
    }).catch(() => { throw new Error("本機 Ollama 無法連線或回應逾時。"); });
    if (!response.ok) throw new Error(response.status === 404
        ? "本機尚未下載 gemma3:4b。" : "本機 Ollama 無法完成分析。");
    const { message } = await response.json();
    if (typeof message?.content !== "string" || !message.content.trim())
        throw new Error("本機模型沒有回傳文字。");
    return message.content.trim();
}

document.querySelector("form").addEventListener("submit", async event => {
    event.preventDefault();
    const button = document.querySelector("button");
    const result = document.querySelector("#result");
    const question = document.querySelector("#question").value.trim();
    if (!question) return;
    button.disabled = true;
    result.textContent = "正在讀取後台營運摘要…";
    try {
        const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
        if (!tab?.url || new URL(tab.url).origin !== AdminOrigin ||
            new URL(tab.url).pathname !== "/admin/dashboard") {
            throw new Error("請在已登入的 LTC 管理後台頁面開啟這個擴充功能。");
        }
        const [injection] = await chrome.scripting.executeScript({ target: { tabId: tab.id }, func: readOverview });
        if (!injection?.result || injection.result.error)
            throw new Error(injection?.result?.error || "無法取得後台摘要。");
        result.textContent = "地端模型分析中…";
        const overview = injection.result;
        const answer = await askLocalModel(question, overview);
        // 畫面上的對照數字直接取自 API，和模型的文字回覆分開顯示。
        result.textContent = "後台即時數字\n完成遊戲紀錄 " + overview.completedSessions
            + " 筆｜待追蹤警示 " + overview.activeAlerts + " 筆\n\nAI 回覆\n" + answer;
    } catch (error) {
        result.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});
