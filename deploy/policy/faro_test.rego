# Unit tests of the policy: it must reject the bad cases and accept the exceptions with a reason. Run: conftest verify. / Pruebas de la política.
package main

import rego.v1

good := {"kind": "Deployment", "metadata": {"name": "x"}, "spec": {"template": {"spec": {"securityContext": {"runAsUser": 1000}, "containers": [{"name": "c", "image": "a:1", "resources": {"limits": {"memory": "64Mi"}}}]}}}}

test_good_passes if count(deny) == 0 with input as good

test_no_limit_denied if {
	bad := json.patch(good, [{"op": "remove", "path": "/spec/template/spec/containers/0/resources"}])
	count(deny) == 1 with input as bad
}

test_latest_denied if {
	bad := json.patch(good, [{"op": "replace", "path": "/spec/template/spec/containers/0/image", "value": "a:latest"}])
	count(deny) == 1 with input as bad
}

test_root_denied if {
	bad := json.patch(good, [{"op": "remove", "path": "/spec/template/spec/securityContext"}])
	count(deny) == 1 with input as bad
}

test_exception_with_reason_accepted if {
	ok := json.patch(good, [{"op": "remove", "path": "/spec/template/spec/securityContext"}, {"op": "add", "path": "/metadata/annotations", "value": {"faro.policy/allow-root": "why"}}])
	count(deny) == 0 with input as ok
}

test_exception_without_reason_rejected if {
	bad := json.patch(good, [{"op": "remove", "path": "/spec/template/spec/securityContext"}, {"op": "add", "path": "/metadata/annotations", "value": {"faro.policy/allow-root": ""}}])
	count(deny) == 1 with input as bad
}

test_privileged_denied if {
	bad := json.patch(good, [{"op": "add", "path": "/spec/template/spec/containers/0/securityContext", "value": {"privileged": true}}])
	count(deny) == 1 with input as bad
}
