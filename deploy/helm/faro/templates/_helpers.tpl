{{- define "faro.secretName" -}}
{{- if .Values.secrets.existingSecret -}}{{ .Values.secrets.existingSecret }}{{- else -}}faro-secrets{{- end -}}
{{- end -}}

{{/* Restrictive container context (UC-83, NFR-31): no root, no privilege escalation, no capabilities, read-only filesystem. */}}
{{- define "faro.containerSecurity" -}}
securityContext:
  runAsNonRoot: true
  allowPrivilegeEscalation: false
  readOnlyRootFilesystem: true
  capabilities: { drop: ["ALL"] }
  seccompProfile: { type: RuntimeDefault }
{{- end -}}

{{/* Common labels. */}}
{{- define "faro.labels" -}}
app.kubernetes.io/part-of: faro
app.kubernetes.io/managed-by: {{ .Release.Service }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end -}}
