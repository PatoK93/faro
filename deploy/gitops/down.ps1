<# Removes what up.ps1 created (premise 19): the Applications (their resources go with them), Argo CD and the namespaces. Images and the delivery cluster stay. / Quita lo de up.ps1; las imágenes y el clúster de entrega quedan. #>
$ErrorActionPreference = 'Continue'
$node = 'faro-delivery-control-plane'
docker exec $node kubectl -n argocd delete application faro-gitops faro-gitops-platform --ignore-not-found --wait=true --timeout=300s
docker exec $node kubectl delete namespace faro-gitops argocd --ignore-not-found --wait=true --timeout=300s
docker exec $node kubectl delete crd applications.argoproj.io applicationsets.argoproj.io appprojects.argoproj.io --ignore-not-found
