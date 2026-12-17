# OctoClient

A client of the [OCTO](https://docs.ventrata.com/) booking API on [Eolent](https://github.com/eolent/eolent): it mirrors a supplier's products and availability into its own tables, and sends bookings to the supplier (hold, confirm, cancel, read back).

The code was written by an AI agent (Claude Code) from the OCTO documentation and Eolent's own tools and documents, first stage by stage (OC2 to OC5) and then again in one run from an empty folder (OC6, the code here), and judged by a contract suite against a fake supplier and a live suite against a sandbox. The brief, the suites, the recorded runs and every human intervention are in [eolent-octo-client-harness](https://github.com/eolent/eolent-octo-client-harness). What the agent found missing in Eolent is in [FINDINGS.md](FINDINGS.md).

Until the Eolent version it was built with is released, it builds against Eolent from source (`0.2.0-alpha.11.src`): the CI builds that commit of eolent-dotnet with the harness's `build/pack-eolent.sh`.

```bash
dotnet restore
dotnet test
dotnet run --project src/OctoClient.Host     # needs PostgreSQL: set APP_CONNECTION, or use the default in Program.cs
```

To sign in the host issues its own tokens (`Tokens:SigningKey`; the accounts and the login are yours): "How people sign in: the host's own tokens" in [AGENTS.md](AGENTS.md) says what is in place, how to mint a development token and what to write.

See [AGENTS.md](AGENTS.md) for the layout, how to add a module and the rules.

To run it for real on a machine of your own (HTTPS, PostgreSQL, backups and a tested restore), follow [DEPLOYMENT.md](DEPLOYMENT.md).
