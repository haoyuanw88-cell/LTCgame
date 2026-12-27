package analytics

// 以後台既有登入和機構範圍取得摘要，只把必要的彙總值交給本機模型。
const localAnalysisJS = `
(() => {
    const form = byId('ltcLocalAnalysis');
    const question = byId('ltcLocalQuestion');
    const button = byId('ltcLocalAnalyze');
    const status = byId('ltcLocalResult');
    const count = value => Number.isSafeInteger(value) && value >= 0 ? value : null;

    form.addEventListener('submit', async event => {
        event.preventDefault();
        const prompt = question.value.trim();
        if (button.disabled || !prompt) return;
        const version = scopeVersion;
        button.disabled = true;
        status.hidden = false;
        status.textContent = '正在讀取後台營運摘要…';
        try {
            const response = await fetch(scopedURL('/api/v1/admin/overview'), {
                credentials: 'same-origin', redirect: 'error', cache: 'no-store',
                signal: AbortSignal.timeout(15000)
            });
            if (!response.ok) throw new Error(response.status === 401 || response.status === 403
                ? '請確認 Google 管理員登入及目前機構的查詢權限。' : '暫時無法讀取後台營運摘要。');
            const data = await response.json();
            if (version !== scopeVersion) return;
            const completed = count(data.completedSessions);
            const alerts = count(data.activeAlerts);
            if (completed === null || alerts === null) throw new Error('後台摘要缺少必要欄位。');
            const overview = {
                completed, alerts, today: count(data.todaySessions), online: count(data.onlineUsers),
                trend: Array.isArray(data.weeklyTrend) ? data.weeklyTrend.slice(0, 7).map(point => ({
                    date: typeof point?.date === 'string' && /^(?:\d{2}\/\d{2}|\d{4}-\d{2}-\d{2})$/.test(point.date) ? point.date : null,
                    sessions: count(point?.sessions),
                    score: Number.isFinite(point?.score) && point.score >= 0 && point.score <= 100 ? point.score : null
                })) : []
            };
            const totals = '後台即時數字\n完成遊戲紀錄 ' + completed + ' 筆｜待追蹤警示 ' + alerts + ' 筆';
            status.textContent = totals + '\n\n地端模型分析中…';
            const local = await fetch('http://127.0.0.1:11435/analyze', {
                method: 'POST', credentials: 'omit', redirect: 'error',
                headers: { 'Content-Type': 'application/json' },
                signal: AbortSignal.timeout(120000),
                body: JSON.stringify({ question: prompt, overview })
            }).catch(() => { throw new Error('無法連線至本機分析服務。請確認服務已啟動，並允許此網站存取本機網路。'); });
            const result = await local.json();
            if (!local.ok || typeof result.answer !== 'string') {
                throw new Error(result.error || '本機模型暫時無法回答。');
            }
            if (version === scopeVersion) status.textContent = totals + '\n\nAI 回覆\n' + result.answer;
        } catch (error) {
            if (version === scopeVersion) status.textContent = error.message;
        } finally {
            button.disabled = false;
        }
    });
    byId('institutionFilter').addEventListener('change', () => {
        status.hidden = true;
        status.textContent = '';
    });
})();
`
