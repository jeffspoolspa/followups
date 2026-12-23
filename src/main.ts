import { serve } from "@hono/node-server";
import { viaCommsservice } from "./email.ts";
import { follow } from "./follow.ts";
import { ionservice } from "./ion.ts";
import { server } from "./server.ts";
import { Store } from "./store.ts";

const setting = (name: string) => {
  const value = process.env[name];
  // A placeholder left in would be a key anyone could guess.
  if (!value || value === "REPLACE_ME") throw new Error(`${name} is not set (see .env.example)`);
  return value;
};

const store = new Store(setting("DATABASE_URL"));
const ion = ionservice(setting("IONSERVICE_URL"), setting("IONSERVICE_KEY"));
const tellOffice = viaCommsservice(setting("COMMSSERVICE_URL"), setting("COMMSSERVICE_KEY"), setting("OFFICE_EMAIL"));
const app = server(store, ion, { apiKey: setting("API_KEY"), publicUrl: setting("PUBLIC_URL") });

store.pool.on("error", failed => console.error("database connection lost:", failed.message));
await store.prepare();
serve({ fetch: app.fetch, port: Number(process.env.PORT ?? 3000) });

// One pass at a time, a minute apart.
const pass = async () => {
  await follow(store, ion, tellOffice).catch(failed => console.error("a pass failed:", failed.message));
  setTimeout(pass, 60_000);
};
void pass();
