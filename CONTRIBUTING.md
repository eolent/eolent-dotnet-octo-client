# Contributing

This repository is the harness of an experiment: an agent builds an OCTO client on Eolent from public inputs, and the harness records and judges it. Pull requests are welcome for the scripts, the fake supplier and the suites.

- **Sign off every commit** (`git commit -s`, [DCO](https://developercertificate.org/)); a check enforces it.
- **No client code here.** The application lives in [eolent-dotnet-octo-client](https://github.com/eolent/eolent-dotnet-octo-client); a client in the harness would be an answer the agent could read. CI refuses C#, Kotlin and Java files.
- **No secrets and no OCTO documentation text.** The documentation is fetched at run time (`build/inputs.txt` pins it). A leak check looks for the sandbox key on every pull request; install the same check locally with `git config core.hooksPath agent/hooks`.
- **Tests:** `agent/test/harness.test.sh` runs everything that needs no agent, supplier or key.
