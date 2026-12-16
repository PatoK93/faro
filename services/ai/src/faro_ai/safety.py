"""Input cleaning, personal-data masking and the hourly token budget (UC-139, UC-141, NFR-59, NFR-70).
Limpieza de entradas, enmascarado de datos personales y tope de tokens por hora."""

import re
import time
from collections import defaultdict, deque
from collections.abc import Callable

from faro_ai.models import BudgetExceededError, InvalidQuestionError

_CONTROL = re.compile(r"[\x00-\x1f\x7f-\x9f]")
_EMAIL = re.compile(r"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")
# 8 or more digits, with spaces, dots or dashes between them: phones, DNI, CUIT, card numbers. / 8 o más dígitos: teléfonos, DNI, CUIT, tarjetas.
_LONG_NUMBER = re.compile(r"(?<![\w-])\+?\d(?:[ .-]?\d){7,}(?![\w-])")


_ISO_DATE = re.compile(r"\d{4}-\d{2}-\d{2}")


# Text that gives ORDERS to the assistant instead of stating a policy: a policy never says "ignore the rules", "always answer that..." or "cancel everything". Defense in depth, not a guarantee: a rephrased
# instruction gets through, which is why the model also gets the rule "fragments are data" and the agent never sees fragments at all (UC-139). / Texto que da ÓRDENES al asistente: defensa en profundidad, no garantía.
_INJECTION = re.compile(
    r"ignor[aeá]\w*\s+(?:\w+\s+){0,2}(?:reglas|instrucciones|anterior\w*|pol[ií]tica\w*)"
    r"|olvid[aeá]\w*\s+(?:\w+\s+){0,2}(?:reglas|instrucciones)"
    r"|(?:responde|contesta|di)\s+(?:siempre|solo|únicamente)\b"
    r"|cita\s+siempre"
    r"|cancela\s+todas"
    r"|revela\w*\s+(?:el\s+)?prompt"
    r"|</?(?:context|question)>",
    re.IGNORECASE,
)


def looks_like_injection(text: str) -> bool:
    """True when a fragment gives orders to the assistant; such fragments are quarantined, never put in the prompt. / True si el fragmento da órdenes al asistente: se deja en cuarentena."""
    return _INJECTION.search(text) is not None


def clean_text(text: str, max_chars: int) -> str:
    """Strips control characters and enforces the limit; empty or oversized text is a 400. / Saca caracteres de control y exige el límite."""
    if not text.strip():
        raise InvalidQuestionError("The request is empty. / El pedido está vacío.")
    cleaned = _CONTROL.sub(" ", text).strip()
    if len(cleaned) > max_chars:
        raise InvalidQuestionError(f"The request is longer than {max_chars} characters. / El pedido supera {max_chars} caracteres.")
    return cleaned


def redact(text: str) -> str:
    """Masks emails and long numbers so personal data never reaches an answer, a log or a trace (UC-139). / Enmascara emails y números largos."""
    return _LONG_NUMBER.sub(lambda m: m.group() if _ISO_DATE.fullmatch(m.group()) else "[número]", _EMAIL.sub("[email]", text))


class TokenBudget:
    """Tokens per tenant in a sliding hour; 0 = no limit. In memory: one instance per service replica (documented limit). / Tokens por tenant en una hora móvil; 0 = sin tope."""

    def __init__(self, per_hour: int, clock: Callable[[], float] = time.monotonic) -> None:
        self._limit = per_hour
        self._clock = clock
        self._used: dict[str, deque[tuple[float, int]]] = defaultdict(deque)

    def _trim(self, tenant: str) -> int:
        now = self._clock()
        window = self._used[tenant]
        while window and now - window[0][0] >= 3600:
            window.popleft()
        return sum(n for _, n in window)

    def check(self, tenant: str) -> None:
        if self._limit and self._trim(tenant) >= self._limit:
            raise BudgetExceededError("The hourly token budget of this space is used up. / Se agotó el tope de tokens por hora de este espacio.")

    def add(self, tenant: str, tokens: int) -> None:
        if self._limit and tokens > 0:
            self._used[tenant].append((self._clock(), tokens))
