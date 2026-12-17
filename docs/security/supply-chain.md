# Supply chain / Cadena de suministro

Status: current

**EN:** Every image Faro releases (`api`, `billing`, `web`, `ai`) gets, in `cd.yml`: a Trivy scan (stops on high or critical with a fix), a CycloneDX SBOM from Syft, a **keyless** Cosign signature of its digest (identity = this workflow, via GitHub OIDC and Sigstore; no private key exists to leak) and the SBOM as a signed attestation. `security.yml` also builds the SBOM of the source tree on every pull request. Practice it on your PC with `dotnet-labs/stage4-security/scripts/supply-chain.sh` (local key, private registry).
**ES:** Cada imagen que Faro publica recibe en `cd.yml`: escaneo Trivy, SBOM CycloneDX de Syft, firma **sin clave** de su digest con Cosign (la identidad es el workflow vía OIDC de GitHub y Sigstore; no existe clave privada que filtrar) y el SBOM como atestación firmada. `security.yml` además genera el SBOM del código en cada PR.

Verify a released image / Verificar una imagen publicada (needs `cosign`; replace `<owner>`, `<version>` and use the digest from the CD summary):

```powershell
cosign verify ghcr.io/<owner>/faro-api@<digest> --certificate-identity-regexp "https://github.com/<owner>/faro/.github/workflows/cd.yml@.*" --certificate-oidc-issuer https://token.actions.githubusercontent.com
cosign verify-attestation --type cyclonedx ghcr.io/<owner>/faro-api@<digest> --certificate-identity-regexp "https://github.com/<owner>/faro/.github/workflows/cd.yml@.*" --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

**EN:** What this does not do yet: the deploy scripts do not refuse an unsigned image (admission policy), and there is no signed build provenance (SLSA L3). Both are written down as TD-48. Concept notes on SLSA and Zero Trust: `dotnet-labs/stage4-security/NOTES.md`.
**ES:** Lo que todavía no hace: los scripts de deploy no rechazan una imagen sin firma (política de admisión) y falta la provenance firmada del build (SLSA L3). Ambos quedan como TD-48.
