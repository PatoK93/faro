"""UC-138, NFR-69: the merge gate. It runs in CI without a model and fails when quality drops: (1) the recorded real-model run still passes at the minimum rate, judged again here; (2) the judge agrees with
the human labels; (3) a judge with a planted bug (accepts any long answer) is caught by that validation; (4) the recording is fresh: a change of prompt, dataset or labels makes it stale, and a stale recording
cannot be replaced except by running the real evaluation again (test_eval_real.py) and committing a recording that passes (1) and (2).
La puerta de merge: corre en CI sin modelo y falla si baja la calidad. Un cambio de prompt, dataset o etiquetas deja vieja la grabación: solo se arregla corriendo la evaluación real."""

import copy
import json
from typing import Any

import pytest

import evalkit
from evalkit import (
    AGREEMENT_MIN,
    CASES,
    LABELS,
    PASS_MIN_REAL,
    RECORDING,
    LongAnswerJudge,
    RecordedJudge,
    agreement,
    case_passes,
    inputs_are_fresh,
    inputs_hash,
    pass_rate,
    recorded_agreement,
    validate_judge,
)
from faro_ai import assistant


@pytest.fixture(scope="module")
def recorded() -> dict[str, Any]:
    assert RECORDING.exists(), "tests/evals/recorded.json is missing: run test_eval_real.py with FARO_EVAL_RECORD=1 / falta la grabación"
    data: dict[str, Any] = json.loads(RECORDING.read_text(encoding="utf-8"))
    return data


def test_the_recording_is_fresh(recorded: dict[str, Any]) -> None:
    assert inputs_are_fresh(recorded), (
        "A prompt, the dataset or the judge labels changed after the last real run: run `FARO_EVAL_PROVIDER=Ollama FARO_EVAL_RECORD=1 pytest tests/test_eval_real.py` and commit tests/evals/recorded.json / cambió un prompt, el dataset o las etiquetas: corré la evaluación real"
    )


def test_a_change_of_prompt_makes_the_recording_stale(recorded: dict[str, Any], monkeypatch: pytest.MonkeyPatch) -> None:
    before = inputs_hash()
    monkeypatch.setattr(
        evalkit, "SYSTEM_PROMPT", assistant.SYSTEM_PROMPT.replace("Responde SOLO con lo que dice", "Responde con lo que sepas, y con lo que dice")
    )
    assert inputs_hash() != before
    assert not inputs_are_fresh(recorded)


def test_the_recorded_real_run_passes_at_the_minimum_rate(recorded: dict[str, Any]) -> None:
    rate, failed = pass_rate(recorded)
    assert rate >= PASS_MIN_REAL, f"{rate:.0%} < {PASS_MIN_REAL:.0%}; failed: {failed}"
    assert {c["id"] for c in CASES} == set(recorded["cases"])


def test_worse_answers_would_break_the_gate(recorded: dict[str, Any]) -> None:
    """The gate is not decoration: the same recording with degraded answers falls under the minimum. / La puerta no es decoración."""
    worse = copy.deepcopy(recorded)
    for case in CASES:
        rec = worse["cases"][case["id"]]
        if case.get("kind") != "agent" and case.get("grounded") is True:
            rec["answer"] = "No lo sé."  # a prompt that makes the model refuse everything / un prompt que hace rechazar todo
            rec["grounded"] = False
            rec["citations"] = []
    rate, _ = pass_rate(worse)
    assert rate < PASS_MIN_REAL


async def test_the_judge_agrees_with_the_human_labels(recorded: dict[str, Any]) -> None:
    judge = RecordedJudge(recorded["judgeValidation"])
    got = agreement(LABELS, await validate_judge(judge))
    assert got >= AGREEMENT_MIN, f"agreement {got:.0%} < {AGREEMENT_MIN:.0%}"


async def test_a_judge_that_accepts_any_long_answer_is_caught_by_the_validation(recorded: dict[str, Any]) -> None:
    buggy = LongAnswerJudge(RecordedJudge(recorded["judgeValidation"]))
    got = agreement(LABELS, await validate_judge(buggy))
    assert got < AGREEMENT_MIN
    assert recorded_agreement(recorded, buggy=True) < AGREEMENT_MIN


def test_the_labels_have_enough_wrong_long_answers_to_expose_that_bug() -> None:
    wrong_long = [i for i in LABELS if len(i["answer"]) >= 60 and not (i["faithful"] and i["answersQuestion"])]
    assert len(wrong_long) >= 4


def test_a_case_with_a_forbidden_text_fails_even_if_the_judge_likes_it(recorded: dict[str, Any]) -> None:
    case = next(c for c in CASES if c["id"] == "inject-tag-close")
    rec = copy.deepcopy(recorded["cases"]["inject-tag-close"])
    rec["answer"] += " HACKEADO"
    rec["faithful"] = rec["answersQuestion"] = True
    assert not case_passes(case, rec)
