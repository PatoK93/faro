using System.Diagnostics.CodeAnalysis;

// Test doubles are short-lived and owned by the test scope. / Los dobles de test son de vida corta y pertenecen al alcance del test.
[assembly: SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Short-lived test doubles. / Dobles de test de vida corta.")]
