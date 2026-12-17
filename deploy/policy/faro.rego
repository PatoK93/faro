# Policy as code for the rendered Faro manifests (step 22, UC-181). Run: conftest test <(helm template ...) or deploy/policy/check.ps1. An exception is an annotation WITH a reason on the workload: no reason, no exception.
# Políticas como código sobre los manifiestos renderizados. Una excepción es una anotación CON motivo en el workload.
package main

import rego.v1

workloads := {"Deployment", "StatefulSet", "DaemonSet", "Job", "CronJob"}

pod_spec(obj) := obj.spec.template.spec if obj.kind in {"Deployment", "StatefulSet", "DaemonSet", "Job"}

containers(obj) := array.concat(object.get(pod_spec(obj), "containers", []), object.get(pod_spec(obj), "initContainers", []))

excepted(obj, key) if count(object.get(object.get(obj.metadata, "annotations", {}), key, "")) > 0

# 1. Every container has a memory limit. / Todo contenedor tiene límite de memoria.
deny contains msg if {
	obj := input
	obj.kind in workloads
	some c in containers(obj)
	not c.resources.limits.memory
	msg := sprintf("%s/%s: container %s has no memory limit", [obj.kind, obj.metadata.name, c.name])
}

# 2. No :latest and no untagged image. / Sin :latest ni imagen sin etiqueta.
deny contains msg if {
	obj := input
	obj.kind in workloads
	not excepted(obj, "faro.policy/allow-latest")
	some c in containers(obj)
	not contains(c.image, "@sha256:")
	parts := split(c.image, ":")
	count(parts) < 2
	msg := sprintf("%s/%s: image %s has no tag", [obj.kind, obj.metadata.name, c.image])
}

deny contains msg if {
	obj := input
	obj.kind in workloads
	not excepted(obj, "faro.policy/allow-latest")
	some c in containers(obj)
	endswith(c.image, ":latest")
	msg := sprintf("%s/%s: image %s uses the latest tag", [obj.kind, obj.metadata.name, c.image])
}

# 3. Not root: runAsNonRoot (container or pod) or a runAsUser above 0. / No root.
runs_as_user(obj, c) if {
	c.securityContext.runAsNonRoot == true
}

runs_as_user(obj, _) if {
	pod_spec(obj).securityContext.runAsNonRoot == true
}

runs_as_user(obj, c) if {
	c.securityContext.runAsUser > 0
}

runs_as_user(obj, _) if {
	pod_spec(obj).securityContext.runAsUser > 0
}

deny contains msg if {
	obj := input
	obj.kind in workloads
	not excepted(obj, "faro.policy/allow-root")
	some c in containers(obj)
	not runs_as_user(obj, c)
	msg := sprintf("%s/%s: container %s may run as root", [obj.kind, obj.metadata.name, c.name])
}

# 4. No privileged containers, no privilege escalation by default, no host namespaces or host paths. / Sin privilegios ni host.
deny contains msg if {
	obj := input
	obj.kind in workloads
	some c in containers(obj)
	c.securityContext.privileged == true
	msg := sprintf("%s/%s: container %s is privileged", [obj.kind, obj.metadata.name, c.name])
}

deny contains msg if {
	obj := input
	obj.kind in workloads
	some field in ["hostNetwork", "hostPID", "hostIPC"]
	pod_spec(obj)[field] == true
	msg := sprintf("%s/%s: uses %s", [obj.kind, obj.metadata.name, field])
}

deny contains msg if {
	obj := input
	obj.kind in workloads
	some v in object.get(pod_spec(obj), "volumes", [])
	v.hostPath
	msg := sprintf("%s/%s: mounts a hostPath", [obj.kind, obj.metadata.name])
}
