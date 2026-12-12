# Deletes the local cluster and everything in it (UC-83, premise 16). Verify: kind get clusters (empty). / Borra el clúster local y todo lo que tiene. Verificar: kind get clusters (vacío).
kind delete cluster --name faro
