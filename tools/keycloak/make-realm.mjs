// Generates realm-faro.json (synthetic users only). Run: node tools/keycloak/make-realm.mjs
// Genera realm-faro.json (solo usuarios sintéticos). Correr: node tools/keycloak/make-realm.mjs
import fs from 'node:fs';

const TENANT_A = '11111111-1111-4111-8111-111111111111'; // Nido Cowork (DevSeeder)
const MEMBER_A = '22222222-2222-4222-8222-222222222222'; // Ana Prueba (DevSeeder)
const TENANT_B = '33333333-3333-4333-8333-333333333333'; // Brújula Hub (another tenant, for leak tests / otro tenant, para pruebas de fuga)
const MEMBER_B = '44444444-4444-4444-8444-444444444444';
const DEMO_PASSWORD = 'Faro-demo-2026!'; // synthetic, dev realm only / sintética, solo realm de desarrollo

const FRONT_ORIGINS = ['http://localhost:4200', 'http://127.0.0.1:4200', 'http://localhost:4210', 'http://localhost:4220', 'http://localhost:4211', 'http://localhost:4221', 'http://localhost:4300'];
const user = (username, role, tenant, member) => ({
  username,
  email: `${username}@example.test`,
  firstName: username,
  lastName: 'Prueba',
  enabled: true,
  emailVerified: true,
  // A platform operator belongs to no tenant: no tenant_id attribute, so the token carries none (BR-63). / Un operador de plataforma no pertenece a ningún tenant: sin atributo tenant_id, así que el token no lleva ninguno (BR-63).
  attributes: { ...(tenant ? { tenant_id: [tenant] } : {}), ...(member ? { member_id: [member] } : {}) },
  credentials: [{ type: 'password', value: DEMO_PASSWORD, temporary: false }],
  realmRoles: [role],
});

const mapper = (name, config, type = 'oidc-usermodel-attribute-mapper') => ({
  name, protocol: 'openid-connect', protocolMapper: type, consentRequired: false, config,
});
const attr = (n) => mapper(n, {
  'user.attribute': n, 'claim.name': n, 'jsonType.label': 'String',
  'access.token.claim': 'true', 'id.token.claim': 'false', 'userinfo.token.claim': 'false',
});

const profile = {
  attributes: [
    { name: 'username', displayName: '${username}', validations: { length: { min: 3, max: 255 } }, permissions: { view: ['admin', 'user'], edit: ['admin', 'user'] } },
    { name: 'email', displayName: '${email}', validations: { email: {} }, permissions: { view: ['admin', 'user'], edit: ['admin', 'user'] } },
    { name: 'firstName', displayName: '${firstName}', permissions: { view: ['admin', 'user'], edit: ['admin', 'user'] } },
    { name: 'lastName', displayName: '${lastName}', permissions: { view: ['admin', 'user'], edit: ['admin', 'user'] } },
    { name: 'tenant_id', displayName: 'Tenant', permissions: { view: ['admin'], edit: ['admin'] } },
    { name: 'member_id', displayName: 'Member', permissions: { view: ['admin'], edit: ['admin'] } },
  ],
};

const realm = {
  realm: 'faro',
  enabled: true,
  sslRequired: 'none',
  registrationAllowed: false,
  loginWithEmailAllowed: false,
  bruteForceProtected: true,
  accessTokenLifespan: 300,
  ssoSessionIdleTimeout: 1800,
  roles: { realm: ['Member', 'Operator', 'TenantAdmin', 'PlatformAdmin'].map((name) => ({ name })) },
  // A realm import with its own clientScopes does not get Keycloak's built-in ones: "basic" (sub) and "profile" are declared here.
  // Un import de realm con clientScopes propios no recibe los de Keycloak: "basic" (sub) y "profile" se declaran acá.
  clientScopes: [{
    name: 'basic',
    protocol: 'openid-connect',
    attributes: { 'include.in.token.scope': 'false', 'display.on.consent.screen': 'false' },
    protocolMappers: [mapper('sub', { 'access.token.claim': 'true', 'introspection.token.claim': 'true' }, 'oidc-sub-mapper')],
  }, {
    name: 'profile',
    protocol: 'openid-connect',
    attributes: { 'include.in.token.scope': 'true', 'display.on.consent.screen': 'false' },
    protocolMappers: [mapper('username', { 'user.attribute': 'username', 'claim.name': 'preferred_username', 'jsonType.label': 'String', 'access.token.claim': 'true', 'id.token.claim': 'true', 'userinfo.token.claim': 'true' })],
  }, {
    name: 'faro-api',
    protocol: 'openid-connect',
    attributes: { 'include.in.token.scope': 'false', 'display.on.consent.screen': 'false' },
    protocolMappers: [
      mapper('audience-faro-api', { 'included.custom.audience': 'faro-api', 'access.token.claim': 'true', 'id.token.claim': 'false' }, 'oidc-audience-mapper'),
      attr('tenant_id'),
      attr('member_id'),
      mapper('roles', { 'claim.name': 'roles', 'multivalued': 'true', 'jsonType.label': 'String', 'access.token.claim': 'true', 'id.token.claim': 'false', 'userinfo.token.claim': 'false' }, 'oidc-usermodel-realm-role-mapper'),
    ],
  }],
  clients: [
    {
      clientId: 'faro-web',
      name: 'Faro web (Angular, public client, code + PKCE)',
      enabled: true,
      publicClient: true,
      standardFlowEnabled: true,
      implicitFlowEnabled: false,
      directAccessGrantsEnabled: false,
      serviceAccountsEnabled: false,
      // 4200 Angular dev, 4210/4220 Angular e2e, 4300 React e2e (keep in step with the front configs). / 4200 Angular dev, 4210/4220 e2e de Angular, 4300 e2e de React (mantener junto a las configs de los fronts).
      redirectUris: FRONT_ORIGINS.map((o) => o + '/*'),
      webOrigins: FRONT_ORIGINS,
      attributes: { 'pkce.code.challenge.method': 'S256', 'post.logout.redirect.uris': FRONT_ORIGINS.map((o) => o + '/*').join('##') },
      defaultClientScopes: ['basic', 'profile', 'faro-api'],
    },
    {
      // Test-only client: password grant so API tests can get real tokens without a browser. Never in production.
      // Cliente solo para pruebas: password grant para que los tests de la API obtengan tokens reales sin navegador. Nunca en producción.
      clientId: 'faro-tests',
      name: 'Faro tests (dev only, direct grant)',
      enabled: true,
      publicClient: true,
      standardFlowEnabled: false,
      directAccessGrantsEnabled: true,
      defaultClientScopes: ['basic', 'profile', 'faro-api'],
    },
  ],
  components: {
    'org.keycloak.userprofile.UserProfileProvider': [{
      providerId: 'declarative-user-profile',
      subComponents: {},
      config: { 'kc.user.profile.config': [JSON.stringify(profile)] },
    }],
  },
  users: [
    user('ana', 'Member', TENANT_A, MEMBER_A),
    user('olga', 'Operator', TENANT_A),
    user('tomas', 'TenantAdmin', TENANT_A),
    user('beto', 'Member', TENANT_B, MEMBER_B),
    user('paula', 'PlatformAdmin', null),
  ],
};

fs.writeFileSync(new URL('./realm-faro.json', import.meta.url), JSON.stringify(realm, null, 2) + '\n');
