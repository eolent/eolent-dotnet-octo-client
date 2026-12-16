import { useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore } from "react";
import type { ReactNode } from "react";
import { ApiError } from "@eolent/api-client";
import type { Client, ClientOptions, Problem } from "@eolent/api-client";
import { AuditClientProvider } from "@eolent/audit";
import { loadAccess } from "@eolent/core";
import type { Access } from "@eolent/core";
import { AccessProvider, AuthProvider } from "@eolent/core/react";
import {
  I18nProvider,
  ProblemAlert,
  Shell,
  createTranslator,
  loadTranslator,
  shellMessages,
  shellMessagesCs,
  useT,
} from "@eolent/shell";
import type { NavigateOptions, Translator } from "@eolent/shell";
import { Alert, AlertDescription, AlertTitle, Button, FormField, Input, Page, Spinner, Stack, Standalone, applyTheme } from "@eolent/ui";
import { createAppClient, createPlatformClient } from "./client.ts";
import type { AppClient } from "./client.ts";
import { JobsClientProvider } from "@eolent/jobs";
import { SettingsClientProvider } from "@eolent/settings";
import { TenantsClientProvider } from "@eolent/tenants";
import { WebhooksClientProvider } from "@eolent/webhooks";
import { AppClientProvider } from "./client-context.tsx";
import { catalog, registry } from "./modules/index.ts";
import { session } from "./session.ts";

const title = "OctoClient";


// The ended-session notice and the handling of a refused token need these two members of the kit's session; an older @eolent/core has neither, and the application must not run without them silently.
function required<T>(member: T | undefined, name: string): T {
  if (member === undefined) {
    throw new Error(`The @eolent/core in use is too old for this application (no ${name}): update the @eolent packages.`);
  }
  return member;
}
const hasEnded = required(session.hasEnded, "session.hasEnded");
const invalidate = required(session.invalidate, "session.invalidate");


/** The path and the query string of the address, and a move that may replace the history entry. */
function usePath(): [string, string, (path: string, options?: NavigateOptions) => void] {
  const [path, setPath] = useState(window.location.pathname);
  const [search, setSearch] = useState(window.location.search);
  useEffect(() => {
    const onPop = (): void => {
      setPath(window.location.pathname);
      setSearch(window.location.search);
    };
    window.addEventListener("popstate", onPop);
    return () => {
      window.removeEventListener("popstate", onPop);
    };
  }, []);
  const navigate = useCallback((next: string, options?: NavigateOptions) => {
    if (options?.replace === true) {
      window.history.replaceState(null, "", next);
    } else {
      window.history.pushState(null, "", next);
    }
    setPath(window.location.pathname);
    setSearch(window.location.search);
  }, []);
  return [path, search, navigate];
}

function problemOf(error: unknown): Problem {
  return error instanceof ApiError
    ? error.problem
    : { type: "urn:eolent:error:Eolent.Unexpected", title: "", status: 0, code: "Eolent.Unexpected", traceId: "" };
}

// onSignedIn: the form signed the person in, so the application loads what they may do (the session only changes its user, which the access effect does not wait for while the form is shown).
function SignIn(props: { readonly problem: Problem | undefined; readonly ended: boolean; readonly onSignedIn: () => void }): ReactNode {
  const t = useT();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [message, setMessage] = useState<string | undefined>(undefined);
  const [pending, setPending] = useState(false);
  return (
    <Standalone narrow>
      <Page title={title}>
        {props.ended ? (
          <Alert>
            <AlertTitle>{t("shell.session.ended.title")}</AlertTitle>
            <AlertDescription>{t("shell.session.ended.detail")}</AlertDescription>
          </Alert>
        ) : null}
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            setPending(true);
            setMessage(undefined);
            session.logIn({ email, password }).then(
              () => {
                setPending(false);
                props.onSignedIn();
              },
              (error: unknown) => {
                setMessage(error instanceof Error ? error.message : "The sign-in failed.");
                setPending(false);
              },
            );
          }}
        >
          <Stack>
            <FormField htmlFor="signin-email" label={t("signin.email")}>
              <Input
                id="signin-email"
                type="email"
                autoComplete="username"
                value={email}
                disabled={pending}
                onChange={(event) => {
                  setEmail(event.target.value);
                }}
              />
            </FormField>
            <FormField htmlFor="signin-password" label={t("signin.password")} error={message}>
              <Input
                id="signin-password"
                type="password"
                autoComplete="current-password"
                value={password}
                disabled={pending}
                aria-invalid={message === undefined ? undefined : true}
                onChange={(event) => {
                  setPassword(event.target.value);
                }}
              />
            </FormField>
            <Button type="submit" disabled={pending}>
              {t("shell.session.signIn")}
            </Button>
          </Stack>
        </form>
        {props.problem === undefined ? null : <ProblemAlert problem={props.problem} />}
      </Page>
    </Standalone>
  );
}

type Phase =
  | { readonly kind: "starting" }
  | { readonly kind: "signedOut"; readonly problem?: Problem | undefined; readonly ended?: boolean }
  | { readonly kind: "loading" }
  | { readonly kind: "ready"; readonly access: Access; readonly client: AppClient; readonly platform: Client };

export function App(): ReactNode {
  const user = useSyncExternalStore(session.subscribe, session.getUser);
  const [phase, setPhase] = useState<Phase>({ kind: "starting" });
  const [path, search, navigate] = usePath();
  const culture = useMemo(() => (window.navigator.languages.some((l) => l.startsWith("cs")) ? "cs" : "en"), []);
  const [translator, setTranslator] = useState<Translator | undefined>();
  // Whether the person is in the application: the host's 401 on the first call is an error to show, a later one ends the session.
  const ready = useRef(false);
  ready.current = phase.kind === "ready";

  useEffect(() => {
    applyTheme(document.documentElement, "system", window.matchMedia("(prefers-color-scheme: dark)").matches);
  }, []);

  // The texts: the backend's localization resources, over the texts of the modules.
  const fallback = useMemo(
    () => ({ ...shellMessages, ...(culture === "cs" ? shellMessagesCs : {}), ...catalog.forCulture(culture) }),
    [culture],
  );
  useEffect(() => {
    let current = true;
    loadTranslator(async (c) => (await fetch(`/api/v1/localization/resources/${c}`)).json(), culture, fallback).then(
      (loaded) => {
        if (current) {
          setTranslator(loaded);
        }
      },
      () => {
        if (current) {
          setTranslator(createTranslator({ culture, messages: {}, fallback }));
        }
      },
    );
    return () => {
      current = false;
    };
  }, [culture, fallback]);

  // Read the stored session (a reload keeps it in sessionStorage), then ask the host what the person may do.
  useEffect(() => {
    let current = true;
    const start = async (): Promise<void> => {
      try {
        await session.getToken();
      } catch {
        // No usable stored session (the kit's session does not reject, but a session of your own may): the sign-in form is shown.
      }
      if (current) {
        setPhase({ kind: "loading" });
      }
    };
    void start();
    return () => {
      current = false;
    };
  }, []);

  // Signed in: the host says what the person may do (GET /api/v1/me/access).
  useEffect(() => {
    if (phase.kind !== "loading" && phase.kind !== "ready") {
      return;
    }
    if (user === undefined) {
      // A session lost without a sign-out (expired, not renewed, refused by the host) says so; a sign-out by the person does not.
      setPhase({ kind: "signedOut", ended: hasEnded() });
      return;
    }
    if (phase.kind === "ready") {
      return;
    }
    let current = true;
    const options: ClientOptions = {
      baseUrl: "",
      getToken: session.getToken,
      getLanguage: () => culture,
      // The host refused the token (revoked, or the session is over): drop it so that the person sees "Your session has ended" and not an error on every page. Not while the access is loaded: that 401 is shown as it is.
      onUnauthorized: ({ sentToken }) => {
        if (sentToken && ready.current) {
          void invalidate();
        }
      },
    };
    const client = createAppClient(options);
    // The screens of the platform modules (users, roles, tenants, the audit log) have a client of their own with the same options.
    const platform = createPlatformClient(options);
    // The host has no identity module, so the application's own module serves the access endpoint (app.MapEolentAccess("<module>")); the kit's description of it types the call whatever the host's description says.
    loadAccess(() => platform.get("/api/v1/me/access", {})).then(
      (access) => {
        if (current) {
          setPhase({ kind: "ready", access, client, platform });
        }
      },
      (error: unknown) => {
        if (current) {
          setPhase({ kind: "signedOut", problem: problemOf(error) });
        }
      },
    );
    return () => {
      current = false;
    };
  }, [phase, user, culture]);

  // The first page the person may open, when the address is the root.
  useEffect(() => {
    if (phase.kind === "ready" && (path === "/" || path === "")) {
      const first = registry.menu(phase.access)[0];
      const route = registry.routes(phase.access).find((r) => r.id === first?.route);
      if (route !== undefined) {
        navigate(route.path, { replace: true });
      }
    }
  }, [phase, path, navigate]);

  if (translator === undefined || phase.kind === "starting" || phase.kind === "loading") {
    return (
      <Standalone>
        <Spinner label="Loading…" />
      </Standalone>
    );
  }
  return (
    <I18nProvider translator={translator}>
      {phase.kind === "signedOut" ? (
        <SignIn
          problem={phase.problem}
          ended={phase.ended === true}
          onSignedIn={() => {
            setPhase({ kind: "loading" });
          }}
        />
      ) : (
        <AuthProvider session={session}>
          <AccessProvider access={phase.access}>
            <AppClientProvider client={phase.client}>
                <TenantsClientProvider client={phase.platform}>
                  <AuditClientProvider client={phase.platform}>
                    <SettingsClientProvider client={phase.platform}>
                      <JobsClientProvider client={phase.platform}>
                        <WebhooksClientProvider client={phase.platform}>
              <Shell
                registry={registry}
                access={phase.access}
                path={path}
                search={search}
                onNavigate={navigate}
                title={title}
                versionCheck={{ current: __EOLENT_BUILD_ID__ }}
                user={user}
                onSignOut={() => {
                  void session.signOut();
                }}
              />
                        </WebhooksClientProvider>
                      </JobsClientProvider>
                    </SettingsClientProvider>
                  </AuditClientProvider>
                </TenantsClientProvider>
            </AppClientProvider>
          </AccessProvider>
        </AuthProvider>
      )}
    </I18nProvider>
  );
}
