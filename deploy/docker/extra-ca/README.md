# Optional extra root CA / CA raíz extra opcional

Status: current

**EN:** If an antivirus or corporate proxy inspects HTTPS on your machine (AVG did), `dotnet restore` and `npm ci` inside the image build fail with "PartialChain" or "certificate verify failed". Put its **root certificate** here as `*.crt` (PEM). The Dockerfiles add it to the build stage only (not to the runtime images). Files `*.crt` are git-ignored; never commit them and never disable certificate verification.
**ES:** Si un antivirus o proxy inspecciona HTTPS en tu máquina (AVG lo hacía), `dotnet restore` y `npm ci` dentro del build fallan con «PartialChain». Poné acá su **certificado raíz** como `*.crt` (PEM). Los Dockerfile lo agregan solo a la etapa de build (no a las imágenes de ejecución). Los `*.crt` no se suben a git; nunca se desactiva la verificación.

Export on Windows / Exportar en Windows (PowerShell):
```powershell
$c = Get-ChildItem Cert:\CurrentUser\Root,Cert:\LocalMachine\Root | Where-Object { $_.Subject -like "*Web/Mail Shield Root*" } | Select-Object -First 1
"-----BEGIN CERTIFICATE-----`n" + [Convert]::ToBase64String($c.RawData,'InsertLineBreaks') + "`n-----END CERTIFICATE-----" | Set-Content deploy/docker/extra-ca/antivirus.crt -Encoding ascii
```
