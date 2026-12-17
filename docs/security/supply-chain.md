# Supply chain / Cadena de suministro

Status: current

**EN:** Every image Faro releases (`api`, `billing`, `web`, `ai`) gets, in `cd.yml`: a Trivy scan (stops on high or critical with a fix), a CycloneDX SBOM from Syft, a **keyless** Cosign signature of its digest (identity = this workflow, via GitHub OIDC and Sigstore; no private key exists to leak) and the SBOM as a signed attestation. `security.yml` also builds the SBOM of the source tree on every pull request. Practice it on your PC with `dotnet-labs/stage4-security/scripts/supply-chain.sh` (local key, private registry).
**ES:** Cada imagen que Faro publica recibe en `cd.yml`: escaneo Trivy, SBOM CycloneDX de Syft, firma **sin clave** de su digest con Cosign (la identidad es el workflow vía OIDC de GitHub y Sigstore; no existe clave privada que filtrar) y el SBOM como atestación firmada. `security.yml` además genera el SBOM del código en cada PR.

Verify a released image / Verificar una imagen publicada (needs `cosign`; replace `<owner>`, `<version>` and use the digest from the CD summary):

```powershell
cosign verify ghcr.io/<owner>/faro-api@<digest> --certificate-identity-regexp "https://github.com/<owner>/faro/.github/workflows/cd.yml@.*" --certificate-oidc-issuer https://token.actions.githubusercontent.com
cosign verify-attestation --type cyclonedx ghcr.io/<owner>/faro-api@<digest> --certificate-identity-regexp "https://github.com/<owner>/faro/.github/workflows/cd.yml@.*" --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

**EN:** Since 2026-12-17 (TD-48 closed) the `verify` job in `cd.yml` runs before any deploy: `cosign verify` (signature), `cosign verify-attestation` (SBOM) and `gh attestation verify` (SLSA build provenance, `actions/attest-build-provenance`); a missing or foreign signature stops the run. Still not done: an admission policy inside the cluster (Patricio's decision: not needed here).
**ES:** Desde el 2026-12-17 (TD-48 cerrada) el job `verify` de `cd.yml` corre antes de todo deploy: `cosign verify` (firma), `cosign verify-attestation` (SBOM) y `gh attestation verify` (procedencia SLSA); si falta la firma o es ajena, la corrida se detiene. Sigue sin haber política de admisión en el clúster (decisión de Patricio: no hace falta).
