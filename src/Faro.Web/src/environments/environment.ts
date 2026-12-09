// Production settings: replace apiBaseUrl with the deployed API in step 12 (Static Web Apps Free has no proxy, so the API enables CORS).
// Config de producción: reemplazar apiBaseUrl por la API desplegada en el paso 12 (Static Web Apps Free no tiene proxy, por eso la API habilita CORS).
// tenantId/memberId are fixed until login arrives in step 10. / tenantId/memberId son fijos hasta que llegue el login en el paso 10.
export const environment = {
  apiBaseUrl: 'http://localhost:5080',
  tenantId: '11111111-1111-4111-8111-111111111111',
  memberId: '22222222-2222-4222-8222-222222222222',
};
