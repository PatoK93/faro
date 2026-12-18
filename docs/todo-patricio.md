# TODO of the owner (hands-on items) / TODO del dueño (cosas a mano)

Status: current

**EN:** Things only Patricio can do, collected from steps 7 to 19. By his order (2026-12-16) they are **considered done for closing the steps** and are kept here, not tracked as blockers. Videos and courses to watch live in `private/GAPS.md`, not here. Nothing in this list changes code or the spec.
**ES:** Cosas que solo puede hacer Patricio, juntadas de los pasos 7 a 19. Por orden suya (2026-12-16) los pasos se cierran **dándolas por hechas**; quedan acá anotadas, sin bloquear. Los videos y cursos están en `private/GAPS.md`. Nada de esto cambia código ni spec.

| # | Step / Paso | Item / Tarea | Where / Dónde |
|---|---|---|---|
| 1 | 7 | Analyze the 153 surviving Stryker mutants and harden tests / Analizar los 153 mutantes sobrevivientes | TD-19, `docs/testing-strategy.md` |
| 2 | 13 | Retire the `.trivyignore` exceptions if fixed base images exist (they expire 2026-12-27); decide runner as a service / Retirar excepciones de `.trivyignore` (vencen 2026-12-27); decidir runner como servicio | `.trivyignore`, `docs/delivery.md` |
| 3 | 15B | Review every AI diff with the roadmap checklist and do the weekly hidden-bug exercise / Revisar cada diff de IA con la lista del roadmap y el ejercicio semanal del bug escondido | roadmap 15B |
| 4 | 15C | Validate the eval judge with your own labels (the 24 current ones were written by Claude) / Validar al juez con tus etiquetas | `services/ai/tests/evals/judge_labels.json` |
| 5 | 17 | Decide RFC-001 (real payment provider) and assign reviewers; record the 3-minute system-design video; do mock interviews and mentoring / Decidir RFC-001 y asignar revisores; grabar el video; simulacros y mentoría | `docs/rfc/RFC-001-billing-real-psp.md`, `docs/system-design.md` |
| 6 | 18 | Do the 3 client calls and the demo in English with recordings; write the case-1 one-pager yourself; give the 15-minute training; write the real postmortem; join real client calls without taking data / Llamadas y demo en inglés con grabación; one-pager del caso 1; capacitación; postmortem real; sumarte a llamadas reales sin llevarte datos | `docs/client-cases/`, TD-42 |
| 7 | 18 | ~~Port one Faro screen to React with AI in a separate lab when you decide / Portar una pantalla a React en un lab aparte~~ DONE by step 23: full React front `web-react/` / HECHO por el paso 23: front React completo | TD-41 (closed) |
| 8 | 19 | Three English CVs (Senior .NET, AI Engineer, Forward); LinkedIn skills and headline (headline after the first AI Engineer application) / Tres CV en inglés; LinkedIn | `docs/achievements.md`, roadmap step 19 |
| 9 | 19 | Record the 3-minute faro-ai demo video; link it from the README / Grabar el video de 3 minutos y enlazarlo | README |
| 10 | 19 | Review, edit and publish the English write-up; fill in the real prototype time and demo result in `achievements.md` / Revisar y publicar el texto; completar tiempo de prototipo y resultado de la demo | `docs/writing/evaluating-a-rag.md` |
| 11 | 19 | Prove spoken English C1 and send the first applications by the roadmap table / Probar inglés C1 hablado y postular según la tabla | roadmap step 19 |
| 12 | 20 | Exclude `D:\Faro\tests\Faro.Api.Tests\bin` in AVG (or reboot) so `Faro.Api.Tests.exe` can be built; read `docs/testing-ai-generated.md` and review the AI-written tests / Excluir esa carpeta en AVG (o reiniciar); leer y revisar las pruebas escritas por IA | TD-46, UC-166 |
| 13 | 21 | Nothing pending: EULA of Kustainer accepted and the KQL ran on a real engine (TD-49); PortSwigger labs done with your session; Burp Suite Community is graphical (not used, ZAP and scripts covered it) / Nada pendiente: EULA aceptado y KQL corrida en motor real; labs de PortSwigger hechos con tu sesión; Burp es gráfico (no se usó) | `dotnet-labs/stage4-security/EXERCISES.md` |
| 14 | 22 | Enable systemd in WSL and do exercise L7 of the lab (changes the PC) / Habilitar systemd en WSL y hacer el ejercicio L7 del lab (cambia la PC) | TD-56, `dotnet-labs/stage4-devops/NOTES.md` |
| 15 | 24 | Nothing pending: `faro-analytics` repo created and CI green; Databricks Free Edition run done (the notebook folder `faro-lab` in your workspace can be deleted). Approve the `prod` deployment of v0.24 in GitHub Actions / Nada pendiente salvo aprobar el deploy a `prod` de la v0.24 en GitHub Actions | TD-64 |
| 16 | 25 | In AVG, exclude the process `dcp.exe` (folder `C:\Users\pato_\.nuget\packages\aspire.cli.win-x64\17.0.2\tools\any\win-x64\versions`) from Web Shield / HTTPS scanning, then run `dotnet run --project src/Faro.AppHost` and look at the Aspire dashboard (TD-69). Do not turn the protection off / En AVG, excluir el proceso `dcp.exe` (carpeta indicada) del escaneo HTTPS y correr el AppHost para ver el panel; no apagar la protección | TD-69, `docs/bootstrap.md` |
