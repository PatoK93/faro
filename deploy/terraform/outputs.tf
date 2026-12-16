output "queues" {
  description = "SQS queue name and URL per Faro queue. / Nombre y URL de cada cola."
  value       = { for k, q in module.messaging.queues : k => { name = q.name, url = q.url } }
}

output "billing_repository_url" {
  value = try(module.compute[0].repository_url, null)
}

output "billing_service" {
  value = try(module.compute[0].service_name, null)
}

output "database_address" {
  value = try(module.database[0].address, null)
}
