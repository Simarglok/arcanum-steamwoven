#!/usr/bin/env python3
"""Asks fresh agents where a behaviour is decided and records what the search cost (ARC-DEV-5905).

    ask.py run --commit SHA --out FILE.json [--agents 10] [--only S1,S2] [--jobs 6]
    ask.py table FILE.json [OTHER.json]

Each answer is one new `claude -p` process: one stated model and effort, only Read, Grep and Glob, no user settings, no memory, no
MCP server. It works in a plain copy of the commit without git history, without this folder and without the baseline page, so
an agent does not come upon the answers or the task that made the change. (It is not locked in: a read outside the copy is not blocked by this tool.) The agent instructions of the commit are loaded as in every session.
A move of files keeps the questions; only the file name in `answers` follows the move. `found_right_later` holds answers the review of the baseline found equally right.
"""
import argparse
import concurrent.futures
import json
import os
import re
import statistics
import subprocess
import tarfile
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
HIDDEN = ("tools/code_questions", "docs/verification/split-baselines.md")
MODEL, EFFORT = "claude-opus-5-6", "low"
PROMPT = """{question}

Search the C# code under src/ of this repository. The answer is the one method whose body makes this decision, not a caller and not a test.
Stop when you are sure. End your reply with one line of JSON and nothing after it:
{{"file": "<file name>.cs", "method": "<method name>"}}"""


def questions():
    return json.loads((HERE / "questions.json").read_text())["questions"]


def answer_of(text):
    """The last {"file", "method"} object of a reply, or None."""
    for found in reversed(re.findall(r"\{[^{}]*\}", text or "")):
        try:
            value = json.loads(found)
        except ValueError:
            continue
        if isinstance(value, dict) and isinstance(value.get("file"), str) and isinstance(value.get("method"), str):
            return value
    return None


def correct(answer, accepted):
    """Right when file name and method name are an accepted pair; a type before the method or a parameter list after it is ignored."""
    if answer is None:
        return False
    method = re.split(r"[(<]", answer["method"].strip())[0].split(".")[-1].strip()
    return f"{Path(answer['file']).name}:{method}" in accepted


def measure(lines):
    """What one stream-json transcript cost: tool calls, tokens and the final text."""
    usage, tools, seen, result = {}, 0, set(), {}
    for line in lines:
        try:
            event = json.loads(line)
        except ValueError:
            continue
        if event.get("type") == "assistant" and not event.get("parent_tool_use_id"):
            message = event["message"]
            usage[message["id"]] = message["usage"]
            for block in message["content"]:
                if block["type"] == "tool_use" and block["id"] not in seen:
                    seen.add(block["id"])
                    tools += 1
        elif event.get("type") == "result":
            result = event
    context = [u["input_tokens"] + u.get("cache_creation_input_tokens", 0) + u.get("cache_read_input_tokens", 0) for u in usage.values()]
    total = result.get("usage", {})
    return {
        "tools": tools,
        "context_first": context[0] if context else 0,
        "context_last": context[-1] if context else 0,
        "read": context[-1] - context[0] if context else 0,
        "output": total.get("output_tokens", 0),
        "all_tokens": sum(total.get(k, 0) for k in ("input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens", "output_tokens")),
        "text": result.get("result"),
        "error": result.get("subtype") if result.get("is_error") or result.get("subtype") != "success" else None,
    }


def copy_of(commit, folder):
    archive = Path(folder) / "tree.tar"
    subprocess.run(["git", "archive", "-o", str(archive), commit], check=True, cwd=HERE.parents[1])
    tree = Path(folder) / "repo"
    with tarfile.open(archive) as tar:
        tar.extractall(tree, members=[m for m in tar if not any(m.name == h or m.name.startswith(h + "/") for h in HIDDEN)], filter="data")
    archive.unlink()
    return tree


def ask(tree, row, agent, model, effort, limit):
    started = time.monotonic()
    command = ["claude", "-p", PROMPT.format(question=row["question"]), "--model", model, "--effort", effort, "--tools", "Read,Grep,Glob",
               "--setting-sources", "project", "--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence",
               "--output-format", "stream-json", "--verbose"]
    environment = {k: v for k, v in os.environ.items() if not k.startswith(("CLAUDE_CODE_", "ORCA_")) and k != "CLAUDECODE"}
    try:
        done = subprocess.run(command, cwd=tree, env=environment, stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=limit)
        cost = measure(done.stdout.splitlines())
        cost["error"] = cost["error"] or (f"exit {done.returncode}" if done.returncode else None)
    except subprocess.TimeoutExpired:
        cost = measure([]) | {"error": f"no answer in {limit} s"}
    answer = answer_of(cost.pop("text"))
    return {"id": row["id"], "area": row["area"], "agent": agent, "answer": answer, "correct": correct(answer, row["answers"] + row.get("found_right_later", [])),
            "seconds": round(time.monotonic() - started), **cost}


def run(args):
    rows = [q for q in questions() if not args.only or q["id"] in args.only.split(",")]
    commit = subprocess.run(["git", "rev-parse", args.commit + "^{commit}"], check=True, capture_output=True, text=True, cwd=HERE).stdout.strip()
    version = subprocess.run(["claude", "--version"], check=True, capture_output=True, text=True).stdout.strip()
    with tempfile.TemporaryDirectory(prefix="code-questions-") as folder:
        tree = copy_of(commit, folder)
        with concurrent.futures.ThreadPoolExecutor(args.jobs) as pool:
            jobs = [pool.submit(ask, tree, row, agent, args.model, args.effort, args.limit) for agent in range(1, args.agents + 1) for row in rows]
            answers = [job.result() for job in jobs]
    answers.sort(key=lambda a: ([q["id"] for q in rows].index(a["id"]), a["agent"]))
    head = {"commit": commit, "model": args.model, "effort": args.effort, "claude": version, "agents": args.agents}
    Path(args.out).write_text(json.dumps(head)[:-1] + ', "answers": [\n' + ",\n".join(json.dumps(a) for a in answers) + "\n]}\n")
    failed = [a for a in answers if a["error"]]
    print(f"{len(answers)} answers, {sum(a['correct'] for a in answers)} correct, {len(failed)} without a result")
    return 1 if failed else 0


def summary(answers):
    return (f"{sum(a['correct'] for a in answers)}/{len(answers)} | {statistics.mean(a['read'] for a in answers):,.0f} | "
            f"{statistics.mean(a['all_tokens'] for a in answers):,.0f} | {statistics.mean(a['tools'] for a in answers):.1f}")


def table(path):
    data = json.loads(Path(path).read_text())
    answers = data["answers"]
    print(f"\n{data['commit'][:9]}, {data['model']}, effort {data['effort']}, Claude Code {data['claude']}, {data['agents']} agents a question\n")
    print("| Question | correct | tokens read (mean) | all tokens (mean) | tool calls (mean) |\n| --- | --- | --- | --- | --- |")
    for key in dict.fromkeys(a["id"] for a in answers):
        print(f"| {key} | {summary([a for a in answers if a['id'] == key])} |")
    for area in dict.fromkeys(a["area"] for a in answers):
        print(f"| **{area}** | {summary([a for a in answers if a['area'] == area])} |")
    print(f"| **all** | {summary(answers)} |")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    asked = commands.add_parser("run")
    asked.add_argument("--commit", required=True)
    asked.add_argument("--out", required=True)
    asked.add_argument("--agents", type=int, default=10)
    asked.add_argument("--jobs", type=int, default=6)
    asked.add_argument("--only")
    asked.add_argument("--model", default=MODEL)
    asked.add_argument("--effort", default=EFFORT)
    asked.add_argument("--limit", type=int, default=600, help="seconds for one answer")
    commands.add_parser("table").add_argument("files", nargs="+")
    args = parser.parse_args()
    if args.command == "run":
        raise SystemExit(run(args))
    for path in args.files:
        table(path)


if __name__ == "__main__":
    main()
