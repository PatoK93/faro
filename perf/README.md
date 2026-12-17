# perf/ — k6 load tests / Pruebas de carga k6

Status: current

**EN:** Moved from `tools/k6` in step 20 (UC-160). Thresholds fail the run (k6 exit code 99), so the CI job `front` fails the pipeline (NFR-80). `load.js`: catalog reads, p95 < 500 ms, no failed request. `booking.js`: create bookings, SLO-1 (errors < 0.5 %) and SLO-2 (p95 < 300 ms). Free: k6 runs in a container.
**ES:** Movido de `tools/k6` en el paso 20 (UC-160). Los umbrales hacen fallar la corrida (k6 sale con 99), así el job `front` de CI frena el pipeline (NFR-80).

```
docker run --rm -i -e API=http://host.docker.internal:5080 -e KC=http://host.docker.internal:8180 -e VUS=20 -e DURATION=60s grafana/k6 run - < perf/load.js
```
