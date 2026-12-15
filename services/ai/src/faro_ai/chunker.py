"""Splits documents into fragments by paragraph (UC-122). Pure and deterministic. / Divide documentos en fragmentos por párrafo. Puro y determinista."""

import hashlib

from faro_ai.models import Chunk, PolicyDocument


def chunk_hash(source: str, ordinal: int, text: str) -> str:
    return hashlib.sha256(f"{source}|{ordinal}|{text}".encode()).hexdigest().upper()


def split(tenant_id: str, doc: PolicyDocument, max_chars: int = 600) -> list[Chunk]:
    chunks: list[Chunk] = []
    buffer: list[str] = []
    size = 0

    def flush() -> None:
        nonlocal size
        if not buffer:
            return
        text = "\n".join(buffer)
        chunks.append(Chunk(tenant_id, doc.source, len(chunks), text, chunk_hash(doc.source, len(chunks), text)))
        buffer.clear()
        size = 0

    for raw in doc.text.split("\n"):
        paragraph = raw.strip()
        if not paragraph:
            continue
        if buffer and size + len(paragraph) + 1 > max_chars:
            flush()
        piece = paragraph[:max_chars]
        size += len(piece) + (1 if buffer else 0)
        buffer.append(piece)
    flush()
    return chunks
