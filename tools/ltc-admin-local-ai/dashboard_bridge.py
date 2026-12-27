"""將 LTC 後台的唯讀營運摘要送給同一台電腦的 Ollama。"""

import json
import re
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from threading import Lock
from urllib.request import Request, urlopen


ORIGIN = "https://staging-hello-8shi.encr.app"
OLLAMA = "http://127.0.0.1:11434/api/chat"
BUSY = Lock()


def count(value):
    return value if type(value) is int and 0 <= value <= 2**53 - 1 else None


def summarize(payload):
    question = payload["question"]
    overview = payload["overview"]
    if not isinstance(question, str) or not 1 <= len(question.strip()) <= 400:
        raise ValueError()
    completed, alerts = count(overview["completed"]), count(overview["alerts"])
    if completed is None or alerts is None:
        raise ValueError()
    trend = []
    for point in overview.get("trend", [])[:7]:
        date = point.get("date")
        if not isinstance(date, str) or not re.fullmatch(r"\d{2}/\d{2}|\d{4}-\d{2}-\d{2}", date):
            continue
        sessions = count(point.get("sessions"))
        score = point.get("score")
        trend.append({"日期": date, "完成場次": sessions,
                      "平均分數": score if type(score) in (int, float) and 0 <= score <= 100 else None})
    facts = {"完成遊戲紀錄": f"{completed} 筆", "待追蹤警示": f"{alerts} 筆",
             "今日新增筆數": count(overview.get("today")), "目前在線人數": count(overview.get("online")),
             "日期趨勢": trend}
    return {"model": "gemma3:4b", "stream": False,
            "options": {"temperature": 0, "num_ctx": 4096, "num_predict": 350},
            "messages": [
                {"role": "system", "content": "你是 LTC 後台助理。請用臺灣繁體中文，僅依營運資料簡短回答問題。"
                 "保留欄位名稱和原始單位，完成場次單位是場，分數單位是分。缺資料時明說，避免醫療判斷。"},
                {"role": "user", "content": json.dumps({"問題": question, "營運資料": facts}, ensure_ascii=False)}
            ]}


class Handler(BaseHTTPRequestHandler):
    def allowed(self):
        return (self.path == "/analyze" and self.headers.get("Host") == "127.0.0.1:11435"
                and self.headers.get("Origin") == ORIGIN)

    def reply(self, code, data=None):
        self.send_response(code)
        if self.allowed():
            self.send_header("Access-Control-Allow-Origin", ORIGIN)
            self.send_header("Vary", "Origin")
        if code == 204:
            self.send_header("Access-Control-Allow-Methods", "POST")
            self.send_header("Access-Control-Allow-Headers", "Content-Type")
            self.send_header("Access-Control-Allow-Private-Network", "true")
        if data is not None:
            body = json.dumps(data, ensure_ascii=False).encode()
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
        self.end_headers()
        if data is not None:
            self.wfile.write(body)

    def do_OPTIONS(self):
        self.reply(204 if self.allowed() else 403)

    def do_POST(self):
        if not self.allowed():
            self.reply(403)
            return
        if self.headers.get_content_type() != "application/json":
            self.reply(415, {"error": "需要 JSON 資料。"})
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 8192:
                raise ValueError()
            self.connection.settimeout(10)
            payload = summarize(json.loads(self.rfile.read(length)))
        except (ValueError, TypeError, KeyError, AttributeError, OSError):
            self.reply(400, {"error": "後台摘要或問題格式有誤。"})
            return
        if not BUSY.acquire(blocking=False):
            self.reply(429, {"error": "本機模型正在回答另一個問題，請稍後再試。"})
            return
        try:
            request = Request(OLLAMA, data=json.dumps(payload).encode(), headers={"Content-Type": "application/json"})
            with urlopen(request, timeout=110) as response:
                answer = json.load(response)["message"]["content"].strip()
            if not answer:
                raise ValueError()
            self.reply(200, {"answer": answer})
        except (ValueError, KeyError, AttributeError, OSError):
            self.reply(502, {"error": "本機 Gemma 無法回答。請確認 Ollama 和 gemma3:4b 可用。"})
        finally:
            BUSY.release()


if __name__ == "__main__":
    with ThreadingHTTPServer(("127.0.0.1", 11435), Handler) as server:
        server.serve_forever()
