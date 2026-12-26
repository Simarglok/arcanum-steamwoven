"""The fixed questions, the grading and the cost reading of the code-finding baseline (ARC-DEV-5905)."""
import json
import unittest
from unittest import mock

from tools.code_questions import ask, draw


class CodeQuestionsTests(unittest.TestCase):
    def test_every_area_has_four_questions_of_different_tasks(self):
        rows = ask.questions()
        self.assertEqual({area: 4 for area in draw.AREAS}, {area: sum(r["area"] == area for r in rows) for area in draw.AREAS})
        self.assertEqual(len(rows), len({r["id"] for r in rows}))
        self.assertEqual(len(rows), len({r["pr"] for r in rows}))

    def test_no_question_names_its_answer(self):
        for row in ask.questions():
            for name in (part for answer in row["answers"] for part in answer.replace(".cs", "").split(":") if part not in ("Apply", "Level", "Execute", "Render", "Perform")):
                self.assertNotIn(name.lower(), row["question"].lower(), row["id"])

    def test_an_answer_is_right_only_with_its_file_and_its_method(self):
        accepted = ["AreaAiHost.cs:Perform"]
        for answer, right in ((("AreaAiHost.cs", "Perform"), True), (("src/Arcanum.World/Ai/AreaAiHost.cs", "AreaAiHost.Perform(string npc)"), True),
                              (("AreaAiHost.cs", "PerformCore"), False), (("Other.cs", "Perform"), False)):
            self.assertEqual(right, ask.correct(dict(zip(("file", "method"), answer)), accepted), answer)
        self.assertFalse(ask.correct(None, accepted))

    def test_the_last_json_line_of_a_reply_is_its_answer(self):
        self.assertEqual({"file": "B.cs", "method": "Two"}, ask.answer_of('see {"file": "A.cs", "method": "One"}\n{"file": "B.cs", "method": "Two"}'))
        self.assertIsNone(ask.answer_of("I found nothing {x}"))

    def test_the_cost_counts_each_message_and_tool_call_once(self):
        def said(number, read, *blocks):
            usage = {"input_tokens": 1, "cache_creation_input_tokens": 9, "cache_read_input_tokens": read, "output_tokens": 5}
            return json.dumps({"type": "assistant", "message": {"id": number, "usage": usage, "content": list(blocks)}})
        call = {"type": "tool_use", "id": "t1", "name": "Grep", "input": {}}
        end = {"type": "result", "subtype": "success", "result": "done", "usage": {"input_tokens": 2, "cache_creation_input_tokens": 18, "cache_read_input_tokens": 190, "output_tokens": 10}}
        cost = ask.measure([said("m1", 40), said("m1", 40, call), said("m2", 150), json.dumps(end), "not json"])
        self.assertEqual((1, 50, 160, 110, 220, None), tuple(cost[k] for k in ("tools", "context_first", "context_last", "read", "all_tokens", "error")))
        self.assertEqual("error_max_turns", ask.measure([json.dumps({"type": "result", "subtype": "error_max_turns"})])["error"])

    def test_a_merge_belongs_to_the_area_with_most_added_lines(self):
        self.assertEqual("ai", draw.area_of({"src/Arcanum.World/Ai/AreaAiHost.cs": 5, "src/Arcanum.Session/A.cs": 4, "tests/A.cs": 90}))
        self.assertEqual("scripts", draw.area_of({"src/Arcanum.World/Scripts/AreaUseScriptHostSlots.cs": 1}))
        for name in ("AreaAiHost", "AreaUseScriptHost", "ScrEffectApplier"):  # before the move
            self.assertIsNotNone(draw.area_of({f"src/{'Arcanum.World'}/{name}.cs": 1}), name)
        self.assertIsNone(draw.area_of({"src/Arcanum.Simulation/A.cs": 5}))

    def test_a_merge_from_before_a_move_counts_for_the_file_where_it_lies_now(self):
        world, session = "src/" + "Arcanum.World", "src/" + "Arcanum.Session"
        tree = f"{world}/Ai/AreaAiHost.cs\n{session}/Items/Coin.cs\n{world}/A/packages.json\n{world}/B/packages.json\n"
        log = (f"@{'a' * 40}\tMerge pull request #7 from x/ARC-AI-6-y\n\n18\t0\t{world}/AreaAiHost.cs\n3\t0\t{session}/Coin.cs\n99\t0\t{session}/Gone.cs\n"
               f"99\t0\t{world}/packages.json\n99\t0\ttools/AreaAiHost.cs\n")
        with mock.patch.object(draw, "git", side_effect=lambda command, *_: tree if command == "ls-tree" else log):
            drawn = draw.draw("x", "s", "u", "seed")
        self.assertEqual({"ai": [{"pr": 7, "code": "ARC-AI-6", "merge": "a" * 9, "files": [f"{world}/Ai/AreaAiHost.cs"]}]}, {area: rows for area, rows in drawn.items() if rows})


if __name__ == "__main__":
    unittest.main()
