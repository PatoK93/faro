# Estimating load and effort with numbers / Estimar carga y esfuerzo con números

Status: current

**EN:** Step 17 (gaps). Rule: write the assumption, do the arithmetic out loud, round to one significant figure, and say what would change the answer. A number without its assumption is an opinion.
**ES:** Paso 17 (gaps). Regla: escribir el supuesto, hacer la cuenta en voz alta, redondear a una cifra y decir qué cambiaría la respuesta. Un número sin su supuesto es una opinión.

## 1. Back-of-the-envelope toolkit / Cuentas de servilleta

| Quantity / Cantidad | Use / Uso |
|---|---|
| 1 day = 86,400 s ≈ 10^5 s | per-day count ÷ 10^5 = average per second / cantidad por día ÷ 10^5 = promedio por segundo |
| Active window | traffic is not flat: Faro is busy about 9 h, so divide by 32,400 s / el tráfico no es plano |
| Peak factor | 3 to 5x the average for human traffic / 3 a 5 veces el promedio |
| Read:write | availability reads are 20 per booking in Faro / 20 lecturas por reserva |
| Cache | misses = reads × (1 − hit rate): 95 % hit sends 5 % to SQL / fallos = lecturas × (1 − aciertos) |
| Storage | rows × bytes per row × 2 (indexes) × replicas / filas × bytes × 2 × réplicas |
| LLM | tokens in/out × price per million ÷ 10^6; check the official price list first (TD-40) / verificar la lista oficial |

## 2. Worked example with Faro / Ejemplo con Faro

**EN:** 5,000 bookings/day → 5,000 ÷ 32,400 ≈ 0.15/s average → ×5 peak ≈ **0.8 writes/s**; reads ×20 = **15/s**; at 95 % hit rate SQL sees ≈ **0.8 reads/s**. One SQL Server and one API replica are enough; the number that matters is not throughput but hot-room contention (ADR-002). Full table to 100x: `docs/system-design.md` section 3. What would change this: a promo that makes everyone book at 09:00 (peak factor 50x, not 5x).
**ES:** 5.000 reservas/día → ≈ 0,15/s promedio → ×5 pico ≈ **0,8 escrituras/s**; lecturas ×20 = **15/s**; con 95 % de aciertos SQL ve ≈ **0,8 lecturas/s**. Alcanza un SQL y una réplica; lo que importa es la contención en una sala caliente (ADR-002). Qué lo cambiaría: una promo donde todos reservan a las 09:00 (pico 50x).

**LLM example / Ejemplo con LLM:** 200 questions/day × (711 in + 560 out tokens) ≈ 142,000 in + 112,000 out per day; at a small model (0.10 / 0.50 USD per million, unverified) ≈ 0.014 + 0.056 = **≈ 0.07 USD/day**. Dominant uncertainty: tokens per call of a real model (measured only locally). / ≈ 0,07 USD/día; la incertidumbre dominante son los tokens de un modelo real.

## 3. Estimating work / Estimar trabajo

1. **EN:** Split until every piece is under 2 days; pieces that cannot be split get a spike first. **ES:** Partir hasta piezas de menos de 2 días; las que no se pueden partir llevan un spike antes.
2. **EN:** Give three numbers per piece: best, likely, worst. Plan with (best + 4×likely + worst) ÷ 6. **ES:** Tres números por pieza: mejor, probable, peor.
3. **EN:** Add the unknowns explicitly: review, deploy, docs, tests (Faro's premises make docs and tests part of the work, so they are in the estimate, not extra). **ES:** Sumar lo implícito: revisión, despliegue, docs, pruebas.
4. **EN:** Give a range and a confidence ("5 to 8 days, 80 % sure"), never one date. Re-estimate when a spike answers a question. **ES:** Dar un rango y una confianza, nunca una fecha sola.
5. **EN:** Track estimate vs actual per step in the step note: your calibration is the real skill. **ES:** Anotar estimado vs real por paso: la calibración es la habilidad.

## 4. Drill / Práctica

**EN:** Pick a Faro step you have not done and estimate it with the five rules above; write the result in `docs/leadership/` as `estimate-<step>.md`; compare with what happened. Done by Patricio (`docs/todo-patricio.md`).
**ES:** Elegí un paso de Faro que no hiciste y estimalo con las cinco reglas; después compará con lo que pasó. Lo hace Patricio.
