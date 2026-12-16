"""UC-139, UC-141: personal-data masking and the token budget. / Enmascarado de datos personales y tope de tokens."""

import pytest

from faro_ai.chat import FakeChat, FallbackChat, Message
from faro_ai.models import BudgetExceededError
from faro_ai.safety import TokenBudget, redact


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("Escribime a ana.perez+x@mail.example.com ya", "Escribime a [email] ya"),
        ("Mi celular es +54 9 11 5555-4444", "Mi celular es [número]"),
        ("DNI 30.123.456 y CUIT 20-30123456-7", "DNI [número] y CUIT [número]"),
        ("Reserva de 4 personas a las 09:00 el 2026-12-08", "Reserva de 4 personas a las 09:00 el 2026-12-08"),  # dates and times stay / fechas y horas quedan
    ],
)
def test_redact_masks_emails_and_long_numbers_only(text: str, expected: str) -> None:
    assert redact(text) == expected


def test_the_budget_counts_per_tenant_in_a_sliding_hour() -> None:
    now = [0.0]
    budget = TokenBudget(100, clock=lambda: now[0])
    budget.check("a")
    budget.add("a", 100)
    with pytest.raises(BudgetExceededError):
        budget.check("a")
    budget.check("b")
    now[0] = 3601
    budget.check("a")  # the hour passed / pasó la hora


def test_a_budget_of_zero_means_no_limit() -> None:
    budget = TokenBudget(0)
    budget.add("a", 10**9)
    budget.check("a")


async def test_the_fallback_model_answers_when_the_main_one_fails() -> None:
    import httpx

    class Down:
        async def chat(self, *_: object, **__: object) -> object:
            raise httpx.ConnectError("down")

    chat = FallbackChat(Down(), FakeChat())  # type: ignore[arg-type]
    turn = await chat.chat([Message("user", "<question>hola</question>")], [], max_tokens=100)
    assert turn.text
