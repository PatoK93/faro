-- Gives the managed identity access to ONE database (UC-91). Run it connected to each database (Faro, FaroBilling) as the Entra administrator of the SQL server
-- (a contained user for an Entra identity cannot be created from Bicep). Replace <identity-name> with the name of the user-assigned identity (id-faro-dev).
-- Da acceso a la identidad administrada en UNA base (UC-91). Correrlo conectado a cada base (Faro, FaroBilling) como administrador Entra del servidor SQL.
-- The app can read and write; schema changes (migrations) are a separate deploy step run by the administrator, so the app cannot alter its own schema (least privilege).
-- La app puede leer y escribir; los cambios de esquema (migraciones) son un paso de despliegue aparte que corre el administrador, así la app no altera su propio esquema.
CREATE USER [<identity-name>] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [<identity-name>];
ALTER ROLE db_datawriter ADD MEMBER [<identity-name>];
