param(
    [string]$RuntimeRoot = "D:\game\MDPro3",
    [string]$ProjectRoot = "D:\game\MDPro3-src",
    [string]$CardLabRoot = "D:\Cards",
    [string]$OutputRoot = "D:\game\MDPro3-src\Logs",
    [switch]$NoFail
)

$ErrorActionPreference = "Stop"

foreach ($path in @($RuntimeRoot, $ProjectRoot, $CardLabRoot)) {
    if (!(Test-Path -LiteralPath $path -PathType Container)) {
        throw "Required folder was not found: $path"
    }
}

New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$jsonPath = Join-Path $OutputRoot "quest-summon-fixture-check-$stamp.json"
$markdownPath = Join-Path $OutputRoot "quest-summon-fixture-check-$stamp.md"
$pythonPath = Join-Path $OutputRoot "quest-summon-fixture-check-$stamp.py"

$python = @'
from __future__ import annotations

import json
import sqlite3
import sys
from pathlib import Path

runtime_root = Path(sys.argv[1])
cardlab_root = Path(sys.argv[2])
json_path = Path(sys.argv[3])
markdown_path = Path(sys.argv[4])

sys.path.insert(0, str(cardlab_root / "cardlab"))

from cardlab.ocg_runner import OcgCoreRunner, split_message_buffer, describe_message  # noqa: E402

LOCATION_DECK = 0x01
LOCATION_HAND = 0x02
LOCATION_MZONE = 0x04
LOCATION_EXTRA = 0x40
POS_FACEUP_ATTACK = 0x01
POS_FACEDOWN_DEFENCE = 0x08

TYPE_LINK = 0x4000000


def database_priority(path: Path) -> int:
    name = path.stem.lower()
    if name == "cards":
        return 0
    if name == "ifanime":
        return 100
    if name.startswith("ifzcg"):
        digits = ""
        for ch in reversed(name):
            if not ch.isdigit():
                break
            digits = ch + digits
        return 300 + (int(digits) if digits else 0)
    return 200


def sorted_database_paths() -> list[Path]:
    expansions = runtime_root / "Expansions"
    return sorted(
        [p for p in expansions.glob("*.cdb") if p.is_file()],
        key=lambda p: (database_priority(p), p.stat().st_mtime, str(p).lower()),
    )


def final_cards(database_paths: list[Path]) -> dict[int, dict]:
    cards: dict[int, dict] = {}
    for path in database_paths:
        con = sqlite3.connect(str(path))
        try:
            rows = con.execute(
                "select datas.id, type, level, def, coalesce(texts.name, '') "
                "from datas left join texts on datas.id=texts.id"
            ).fetchall()
        finally:
            con.close()
        for card_id, card_type, level, defense, name in rows:
            cards[int(card_id)] = {
                "id": int(card_id),
                "type": int(card_type or 0),
                "level": int(level or 0),
                "def": int(defense or 0),
                "name": name or "",
                "database": path.name,
            }
    return cards


class FixtureRunner:
    def __init__(self, database_paths: list[Path]) -> None:
        expansions = runtime_root / "Expansions"
        self.runner = OcgCoreRunner(
            database_paths=database_paths,
            script_roots=[expansions / "script"],
            script_zips=[expansions / "script.zip", runtime_root / "Data" / "script.zip"],
        )
        self.runner.load()
        self.core = self.runner._core

    def close(self) -> None:
        self.runner.close()

    def _new_basic_duel(self, seed: int):
        duel = self.core.create_duel(seed)
        if not duel:
            raise RuntimeError("ocgcore create_duel returned null")
        self.core.set_player_info(duel, 0, 8000, 0, 0)
        self.core.set_player_info(duel, 1, 8000, 0, 0)
        return duel

    def _add_padding_decks(self, duel) -> None:
        for index, card_id in enumerate([100402, 100403, 100404, 100405, 100406]):
            self.core.new_card(duel, card_id, 0, 0, LOCATION_DECK, index, POS_FACEDOWN_DEFENCE)
        for index, card_id in enumerate([100397, 100398, 100399, 100400, 100401]):
            self.core.new_card(duel, card_id, 1, 1, LOCATION_DECK, index, POS_FACEDOWN_DEFENCE)

    def check_direct_extra_summon(self, name: str, extra_id: int, material_ids: list[int]) -> dict:
        self.runner._reset_run_state()
        duel = self._new_basic_duel(extra_id)
        try:
            self.core.new_card(duel, extra_id, 0, 0, LOCATION_EXTRA, 0, POS_FACEDOWN_DEFENCE)
            for sequence, card_id in enumerate(material_ids):
                self.core.new_card(duel, card_id, 0, 0, LOCATION_MZONE, sequence, POS_FACEUP_ATTACK)
            self._add_padding_decks(duel)
            self.core.start_duel(duel, 5 << 16)
            special_ids: list[int] = []
            for step in range(96):
                result = int(self.core.process(duel))
                length = result & 0xFFFF
                raw = b""
                if length:
                    self.core.get_message(duel, self.runner._message_buffer)
                    raw = bytes(self.runner._message_buffer[:length])
                for index, segment in enumerate(split_message_buffer(raw)):
                    entry = describe_message(segment, step, result, index)
                    if entry.get("message_id") == 11:
                        for group in entry["select_idle"]["groups"]:
                            if group.get("name") == "special_summon":
                                special_ids.extend(int(item["code"]) for item in group.get("items", []))
                        return {
                            "name": name,
                            "kind": "direct_extra",
                            "expected": extra_id,
                            "materials": material_ids,
                            "status": "ok" if extra_id in special_ids else "fail",
                            "special_summon": special_ids,
                            "core_errors": list(self.runner.core_errors),
                            "missing_scripts": list(self.runner.missing_scripts),
                        }
                    self.runner._auto_response(duel, segment)
                if result in {0, -1} and not raw:
                    break
            return {
                "name": name,
                "kind": "direct_extra",
                "expected": extra_id,
                "materials": material_ids,
                "status": "fail",
                "special_summon": special_ids,
                "core_errors": list(self.runner.core_errors),
                "missing_scripts": list(self.runner.missing_scripts),
            }
        finally:
            self.core.end_duel(duel)

    def check_whitehole_fusion(self) -> dict:
        extra_id = 99993
        fusion_spell = 24094653
        self.runner._reset_run_state()
        duel = self._new_basic_duel(extra_id)
        activated = False
        target_selected = False
        selected_ptrs: list[int] = []
        sp_summoning = False
        try:
            self.core.new_card(duel, extra_id, 0, 0, LOCATION_EXTRA, 0, POS_FACEDOWN_DEFENCE)
            for sequence, card_id in enumerate([100397, 100398, 100399]):
                self.core.new_card(duel, card_id, 0, 0, LOCATION_HAND, sequence, POS_FACEDOWN_DEFENCE)
            self.core.new_card(duel, fusion_spell, 0, 0, LOCATION_HAND, 3, POS_FACEDOWN_DEFENCE)
            self._add_padding_decks(duel)
            self.core.start_duel(duel, 5 << 16)
            for step in range(180):
                result = int(self.core.process(duel))
                length = result & 0xFFFF
                raw = b""
                if length:
                    self.core.get_message(duel, self.runner._message_buffer)
                    raw = bytes(self.runner._message_buffer[:length])
                for index, segment in enumerate(split_message_buffer(raw)):
                    entry = describe_message(segment, step, result, index)
                    message_id = entry.get("message_id")
                    if message_id == 11 and not activated:
                        activate_items = [
                            item
                            for group in entry["select_idle"]["groups"]
                            if group.get("name") == "activate"
                            for item in group.get("items", [])
                        ]
                        for activate_index, item in enumerate(activate_items):
                            if int(item.get("code", -1)) == fusion_spell:
                                self.core.set_responsei(duel, 5 + (activate_index << 16))
                                activated = True
                                break
                        if activated:
                            continue
                    if message_id == 15:
                        select_card = entry.get("select_card", {})
                        if any(int(item.get("code", -1)) == extra_id for item in select_card.get("items", [])):
                            target_selected = True
                        self.runner._auto_response(duel, segment)
                        continue
                    if message_id == 26:
                        minimum = segment[4] if len(segment) > 4 else 1
                        count = segment[6] if len(segment) > 6 else 0
                        finishable = segment[2] != 0 if len(segment) > 2 else False
                        if finishable and len(selected_ptrs) >= minimum:
                            self.core.set_responsei(duel, 0xFFFFFFFF)
                        else:
                            choice = next((idx for idx in range(count) if idx not in selected_ptrs), None)
                            if choice is None:
                                self.core.set_responsei(duel, 0xFFFFFFFF)
                            else:
                                selected_ptrs.append(choice)
                                self.runner._set_response_bytes(duel, bytes([1, choice]))
                        continue
                    if message_id == 62:
                        summoning = entry.get("summoning", {})
                        if int(summoning.get("code", -1)) == extra_id:
                            sp_summoning = True
                            return {
                                "name": "fusion-whitehole",
                                "kind": "fusion_spell",
                                "expected": extra_id,
                                "materials": [100397, 100398, 100399],
                                "fusion_spell": fusion_spell,
                                "status": "ok",
                                "activated": activated,
                                "target_selected": target_selected,
                                "selected_ptrs": selected_ptrs,
                                "sp_summoning": sp_summoning,
                                "core_errors": list(self.runner.core_errors),
                                "missing_scripts": list(self.runner.missing_scripts),
                            }
                    self.runner._auto_response(duel, segment)
                if result in {0, -1} and not raw:
                    break
            return {
                "name": "fusion-whitehole",
                "kind": "fusion_spell",
                "expected": extra_id,
                "materials": [100397, 100398, 100399],
                "fusion_spell": fusion_spell,
                "status": "fail",
                "activated": activated,
                "target_selected": target_selected,
                "selected_ptrs": selected_ptrs,
                "sp_summoning": sp_summoning,
                "core_errors": list(self.runner.core_errors),
                "missing_scripts": list(self.runner.missing_scripts),
            }
        finally:
            self.core.end_duel(duel)


def main() -> int:
    database_paths = sorted_database_paths()
    cards = final_cards(database_paths)
    runner = FixtureRunner(database_paths)
    results: list[dict] = []
    try:
        link_material_pool = [100397, 100398, 100399, 100400, 100401]
        link_cards = [
            card
            for card in cards.values()
            if card["database"].lower() == "ifzcg2.cdb" and (card["type"] & TYPE_LINK)
        ]
        for card in sorted(link_cards, key=lambda item: item["id"]):
            rating = card["level"] & 0xFF
            count = max(1, min(rating if rating else 1, len(link_material_pool)))
            results.append(
                runner.check_direct_extra_summon(
                    f"link-{card['id']}",
                    int(card["id"]),
                    link_material_pool[:count],
                )
            )
        results.append(runner.check_direct_extra_summon("xyz-depth", 100352, [100397, 100398, 100399]))
        results.append(runner.check_direct_extra_summon("synchro-armor", 77239970, [77239972, 99991, 99999]))
        results.append(runner.check_whitehole_fusion())
    finally:
        runner.close()

    failures = [item for item in results if item.get("status") != "ok"]
    output = {
        "runtime_root": str(runtime_root),
        "database_paths": [str(path) for path in database_paths],
        "result_count": len(results),
        "failure_count": len(failures),
        "results": results,
    }
    json_path.write_text(json.dumps(output, ensure_ascii=False, indent=2), encoding="utf-8")

    lines = [
        "# Quest Summon Fixture Check",
        "",
        f"- Runtime root: `{runtime_root}`",
        f"- Fixtures: {len(results)}",
        f"- Failures: {len(failures)}",
        "",
        "## Results",
        "",
    ]
    for item in results:
        status = item.get("status")
        expected = item.get("expected")
        materials = ",".join(str(card_id) for card_id in item.get("materials", []))
        lines.append(f"- `{status}` {item.get('name')} expected={expected} materials=[{materials}] kind={item.get('kind')}")
        for error in item.get("core_errors", [])[:3]:
            lines.append(f"  - core error: `{error}`")
        for missing in item.get("missing_scripts", [])[:3]:
            lines.append(f"  - missing script: `{missing}`")
    if failures:
        lines.extend(["", "## Failures", ""])
        for item in failures:
            lines.append(f"- `{item.get('name')}` expected={item.get('expected')} status={item.get('status')}")
    lines.extend(["", f"Full JSON: `{json_path}`"])
    markdown_path.write_text("\n".join(lines), encoding="utf-8")

    print(f"Quest summon fixture check JSON: {json_path}")
    print(f"Quest summon fixture check report: {markdown_path}")
    if failures:
        print("Failures:")
        for item in failures:
            print(f" - {item.get('name')} expected={item.get('expected')}")
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
'@

Set-Content -LiteralPath $pythonPath -Value $python -Encoding UTF8

& py -3.10 $pythonPath $RuntimeRoot $CardLabRoot $jsonPath $markdownPath
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0 -and !$NoFail) {
    throw "Quest summon fixture check failed with exit code $exitCode. Report: $markdownPath"
}

Write-Host "Quest summon fixture check completed. Report: $markdownPath"
