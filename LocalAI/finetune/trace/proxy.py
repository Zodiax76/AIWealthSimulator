"""A logging pass-through for AIWealth's Ollama: listen on 11536, forward everything to 11535, and append each
/api/chat request and its full response to chat-log.jsonl, so the exact prompt the app sends can be replayed."""
import http.server
import json
import pathlib
import time
import urllib.request

UPSTREAM = "http://127.0.0.1:11535"
LOG = pathlib.Path(__file__).with_name("chat-log.jsonl")


class Handler(http.server.BaseHTTPRequestHandler):
    def _forward(self, method):
        body = None
        if method == "POST":
            if self.headers.get("Content-Length"):
                body = self.rfile.read(int(self.headers["Content-Length"]))
            else:                                   # .NET's HttpClient sends JSON content chunked
                parts = []
                while True:
                    size = int(self.rfile.readline().split(b";")[0].strip() or b"0", 16)
                    if size == 0:
                        self.rfile.readline()
                        break
                    parts.append(self.rfile.read(size))
                    self.rfile.readline()
                body = b"".join(parts)
        req = urllib.request.Request(UPSTREAM + self.path, data=body, method=method,
                                     headers={"Content-Type": self.headers.get("Content-Type", "application/json")})
        try:
            with urllib.request.urlopen(req, timeout=1800) as r:
                status, data, ctype = r.status, r.read(), r.headers.get("Content-Type", "application/json")
        except urllib.error.HTTPError as e:
            status, data, ctype = e.code, e.read(), "application/json"
        if self.path.startswith("/api/chat") and body:
            with LOG.open("a", encoding="utf-8") as f:
                f.write(json.dumps({"at": time.strftime("%H:%M:%S"), "request": json.loads(body),
                                    "response": data.decode("utf-8", "replace")}, ensure_ascii=False) + "\n")
        self.send_response(status)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        self._forward("GET")

    def do_POST(self):
        self._forward("POST")

    def log_message(self, *args):
        pass


if __name__ == "__main__":
    http.server.ThreadingHTTPServer(("127.0.0.1", 11536), Handler).serve_forever()
