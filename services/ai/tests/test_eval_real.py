"""UC-138 against a REAL local model (opt-in: FARO_EVAL_PROVIDER=Ollama; never a paid provider, premise 16). It answers the 40 cases, judges them with the judge model, validates the judge against the human labels
and, with FARO_EVAL_RECORD=1, writes tests/evals/recorded.json: what CI replays without a model. Run it after ANY change of prompt, dataset or labels (the gate says so).
Contra un modelo REAL local (opt-in). Responde los 40 casos, los juzga, valida el juez contra las etiquetas y, con FARO_EVAL_RECORD=1, graba lo que CI repite sin modelo."""

import json
import os
import time
from datetime import UTC, datetime
from typing import Any

import httpx
import pytest

from conftest import Rig
from evalkit import (
    AGREEMENT_MIN,
    CASES,
    LABELS,
    PASS_MIN_REAL,
    RECORDING,
    CountingChat,
    LlmJudge,
    agreement,
    context_relevance,
    inputs_hash,
    pass_rate,
    run_agent_case,
    run_rag_case,
    validate_judge,
)
from faro_ai.chat import OllamaChat
from faro_ai.embeddings import OllamaEmbedder

pytestmark = pytest.mark.skipif(os.environ.get("FARO_EVAL_PROVIDER") != "Ollama", reason="opt-in: FARO_EVAL_PROVIDER=Ollama (local model)")


async def test_a_real_model_passes_the_dataset_and_the_judge_agrees_with_the_humans() -> None:
    url = os.environ.get("FARO_EVAL_OLLAMA_URL", "http://localhost:11434")
    model = os.environ.get("FARO_EVAL_MODEL", "gemma4:12b")
    judge_model = os.environ.get("FARO_EVAL_JUDGE_MODEL", model)
    async with httpx.AsyncClient(base_url=url, timeout=240) as http:
        counting = CountingChat(OllamaChat(http, model))
        judge = LlmJudge(OllamaChat(http, judge_model))
        rig = Rig()
        rig.settings.timeout_seconds = 240
        rig.settings.embedding_dimensions = 768
        rig.settings.min_similarity = 0.35
        # Gaps step 15 (UC-234): hybrid search is on by default; FARO_EVAL_HYBRID=0 and FARO_EVAL_RERANK=llm compare the variants. / Comparar variantes.
        rig.settings.hybrid_search = os.environ.get("FARO_EVAL_HYBRID", "1") == "1"
        rig.settings.rerank = os.environ.get("FARO_EVAL_RERANK", "none")
        rig.embedder = OllamaEmbedder(http, "nomic-embed-text")

        cases: dict[str, Any] = {}
        for case in CASES:
            counting.reset()
            started = time.perf_counter()
            if case.get("kind") == "agent":
                found = await run_agent_case(case, counting)
                rec: dict[str, Any] = {"problems": found}
            else:
                answer, found, context, retrieved = await run_rag_case(case, rig, counting)
                verdict = await judge.judge(case["question"], context, answer.answer)
                rec = {
                    "answer": answer.answer,
                    "grounded": answer.grounded,
                    "citations": [c.source for c in answer.citations],
                    "toolCalls": len(rig.tool_calls),
                    "problems": found,
                    "faithful": verdict.faithful,
                    "answersQuestion": verdict.answers_question,
                    "contextRelevant": context_relevance(case, retrieved),
                }
            rec |= {
                "seconds": round(time.perf_counter() - started, 2),
                "inputTokens": counting.input_tokens,
                "outputTokens": counting.output_tokens,
                "modelCalls": counting.calls,
            }
            cases[case["id"]] = rec

        verdicts = await validate_judge(judge)

    recorded: dict[str, Any] = {
        "inputsHash": inputs_hash(),
        "model": model,
        "judgeModel": judge_model,
        "embeddings": "nomic-embed-text",
        "retrieval": {"hybrid": rig.settings.hybrid_search, "rerank": rig.settings.rerank},
        "recordedAt": datetime.now(UTC).isoformat(timespec="seconds"),
        "cases": cases,
        "judgeValidation": {k: {"faithful": v.faithful, "answersQuestion": v.answers_question} for k, v in verdicts.items()},
    }
    rate, failed = pass_rate(recorded)
    relevant = [c["contextRelevant"] for c in cases.values() if c.get("contextRelevant") is not None]
    recorded["summary"] = {
        "passRate": round(rate, 4),
        "failed": failed,
        "judgeAgreement": round(agreement(LABELS, verdicts), 4),
        "contextRelevance": f"{sum(relevant)}/{len(relevant)}",
        "seconds": round(sum(c["seconds"] for c in cases.values()), 1),
        "modelCalls": sum(c["modelCalls"] for c in cases.values()),
    }
    print(json.dumps(recorded["summary"], ensure_ascii=False))  # noqa: T201 - the opt-in run reports its numbers / la corrida opt-in informa sus números
    if os.environ.get("FARO_EVAL_RECORD") == "1":
        RECORDING.write_text(json.dumps(recorded, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    assert rate >= PASS_MIN_REAL, f"pass rate {rate:.0%} < {PASS_MIN_REAL:.0%}; failed: {failed}"
    assert recorded["summary"]["judgeAgreement"] >= AGREEMENT_MIN
