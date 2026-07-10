from __future__ import annotations

import argparse
import hashlib
import json
import os
import sys
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any


DEFAULT_AGENT_ROOT = Path(os.environ.get("YGO_AGENT_ROOT", "D:/Ygo\u2014Agent"))
DEFAULT_MODEL = DEFAULT_AGENT_ROOT / "models/action_advantage/critic_delta_blend_old_v1_new_mixed1200_sarsa100_a35.json"


class A35Chooser:
    def __init__(
        self,
        *,
        agent_root: Path,
        model_path: Path,
        repeat_penalty: float,
        history_limit: int,
        verbose: bool,
    ) -> None:
        self.agent_root = agent_root
        self.model_path = model_path
        self.repeat_penalty = max(0.0, repeat_penalty)
        self.history_limit = max(0, history_limit)
        self.verbose = verbose
        self.requests = 0
        self.started_at = time.time()
        self._history: dict[str, int] = {}

        if str(agent_root) not in sys.path:
            sys.path.insert(0, str(agent_root))
        from ygo_agent.action_advantage_policy import load_action_advantage_policy

        self.policy = load_action_advantage_policy(model_path)

    def choose(self, payload: dict[str, Any]) -> dict[str, Any]:
        self.requests += 1
        kind = str(payload.get("kind") or "")
        player = int(payload.get("player", 0) or 0)
        observation = payload.get("observation")
        legal_actions = payload.get("legal_actions")
        context = payload.get("context")

        if not kind:
            return self._bad("missing kind")
        if not isinstance(observation, dict):
            return self._bad("missing observation")
        if not isinstance(legal_actions, list) or not legal_actions:
            return self._bad("missing legal_actions")
        if not all(isinstance(action, dict) for action in legal_actions):
            return self._bad("legal_actions must be objects")
        if not isinstance(context, dict):
            context = {}

        rows = self.policy.score_actions(
            kind=kind,
            player=player,
            observation=observation,
            legal_actions=legal_actions,
            context=context,
        )
        if not rows:
            return self._bad("model returned no scores")

        state_key = self._state_key(kind, player, observation, context)
        ranked = []
        for row in rows:
            index = int(row.get("index", -1))
            if index < 0 or index >= len(legal_actions):
                continue
            raw_score = float(row.get("raw_score", 0.0))
            repeat_count = self._history.get(self._history_key(state_key, legal_actions[index]), 0)
            adjusted_score = raw_score - self.repeat_penalty * repeat_count
            ranked.append((adjusted_score, raw_score, -index, row, repeat_count))
        if not ranked:
            return self._bad("model scores did not map to legal actions")

        ranked.sort(reverse=True)
        adjusted_score, raw_score, _, selected, repeat_count = ranked[0]
        index = int(selected["index"])
        self._remember(state_key, legal_actions[index])

        if self.verbose:
            action_name = legal_actions[index].get("name", "indexed")
            print(
                f"[a35] {kind} index={index} action={action_name} "
                f"raw={raw_score:.4f} adjusted={adjusted_score:.4f} repeat={repeat_count}",
                flush=True,
            )

        return {
            "ok": True,
            "index": index,
            "reason": "a35",
            "raw_score": raw_score,
            "adjusted_score": adjusted_score,
            "top": self._top_debug(ranked),
        }

    def health(self) -> dict[str, Any]:
        return {
            "ok": True,
            "model": str(self.model_path),
            "agent_root": str(self.agent_root),
            "requests": self.requests,
            "uptime_seconds": round(time.time() - self.started_at, 3),
        }

    def _remember(self, state_key: str, action: dict[str, Any]) -> None:
        if self.history_limit <= 0:
            return
        key = self._history_key(state_key, action)
        self._history[key] = self._history.get(key, 0) + 1
        if len(self._history) > self.history_limit:
            for old_key in list(self._history.keys())[: max(1, self.history_limit // 8)]:
                self._history.pop(old_key, None)

    def _state_key(
        self,
        kind: str,
        player: int,
        observation: dict[str, Any],
        context: dict[str, Any],
    ) -> str:
        stable_context = {
            key: value
            for key, value in context.items()
            if key not in {"candidate_count"}
        }
        return self._digest(
            {
                "kind": kind,
                "player": player,
                "observation": observation,
                "context": stable_context,
            }
        )

    def _history_key(self, state_key: str, action: dict[str, Any]) -> str:
        return state_key + ":" + self._digest(action)

    def _digest(self, value: Any) -> str:
        data = json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        return hashlib.blake2b(data, digest_size=16).hexdigest()

    def _top_debug(self, ranked: list[tuple[float, float, int, dict[str, Any], int]]) -> list[dict[str, Any]]:
        result = []
        for adjusted_score, raw_score, neg_index, row, repeat_count in ranked[:5]:
            result.append(
                {
                    "index": int(row["index"]),
                    "name": row.get("name", "indexed"),
                    "raw_score": raw_score,
                    "adjusted_score": adjusted_score,
                    "repeat": repeat_count,
                    "action_index": row.get("action_index"),
                }
            )
        return result

    def _bad(self, reason: str) -> dict[str, Any]:
        return {"ok": False, "index": -1, "reason": reason}


class A35Handler(BaseHTTPRequestHandler):
    chooser: A35Chooser
    max_body_bytes: int = 2_000_000

    def do_GET(self) -> None:
        if self.path.rstrip("/") == "/health":
            self._write_json(200, self.chooser.health())
            return
        self._write_json(404, {"ok": False, "reason": "not found"})

    def do_POST(self) -> None:
        if self.path.rstrip("/") != "/choose":
            self._write_json(404, {"ok": False, "index": -1, "reason": "not found"})
            return

        try:
            length = int(self.headers.get("Content-Length", "0"))
            if length <= 0 or length > self.max_body_bytes:
                self._write_json(200, {"ok": False, "index": -1, "reason": "invalid body length"})
                return
            body = self.rfile.read(length)
            payload = json.loads(body.decode("utf-8"))
            if not isinstance(payload, dict):
                self._write_json(200, {"ok": False, "index": -1, "reason": "payload must be object"})
                return
            self._write_json(200, self.chooser.choose(payload))
        except Exception as exc:
            self._write_json(200, {"ok": False, "index": -1, "reason": str(exc)})

    def log_message(self, format: str, *args: Any) -> None:
        return

    def _write_json(self, status: int, payload: dict[str, Any]) -> None:
        data = json.dumps(payload, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="MDPro3/WindBot a35 action-advantage sidecar")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=10099)
    parser.add_argument("--agent-root", type=Path, default=DEFAULT_AGENT_ROOT)
    parser.add_argument("--model", type=Path, default=DEFAULT_MODEL)
    parser.add_argument("--repeat-penalty", type=float, default=0.05)
    parser.add_argument("--history-limit", type=int, default=4096)
    parser.add_argument("--max-body-bytes", type=int, default=2_000_000)
    parser.add_argument("--verbose", action="store_true")
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    agent_root = args.agent_root.resolve()
    model_path = args.model.resolve()
    if not agent_root.exists():
        print(f"agent root not found: {agent_root}", file=sys.stderr)
        return 2
    if not model_path.exists():
        print(f"a35 model not found: {model_path}", file=sys.stderr)
        return 2

    chooser = A35Chooser(
        agent_root=agent_root,
        model_path=model_path,
        repeat_penalty=args.repeat_penalty,
        history_limit=args.history_limit,
        verbose=args.verbose,
    )
    A35Handler.chooser = chooser
    A35Handler.max_body_bytes = max(1, args.max_body_bytes)
    server = ThreadingHTTPServer((args.host, args.port), A35Handler)
    print(f"[a35] sidecar listening on http://{args.host}:{args.port}/choose", flush=True)
    print(f"[a35] model={model_path}", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("[a35] stopped", flush=True)
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
