# ADR 0011 — Coordinate the integration host shutdown

Accepted for checkpoint verification, 2026-12-02.

The final Host run passed all 74 cases but failed collection cleanup with EventLogInternal disposed while Host.StopAsync was still logging Stopped. A subsequent isolated Outbox run passed, so case counts alone cannot close this intermittent gate. The existing DI provider ownership fix remains valid and is not removed.

Microsoft's .NET 10.0.13 sources show two shutdown callers in minimal-host integration tests: WebApplicationFactory's DeferredHost.StopAsync forwards to the captured host; the entrypoint RunAsync also responds to ApplicationStopping by calling StopAsync and then disposing the host. Independent StopAsync calls may finish at different times. EventLogLoggerProvider.Dispose closes the EventLogSettings-backed EventLog; the other stop can then still write its final log. This explains the observed stack; a short isolated host probe does not reproduce the timing reliably.

Only integration fixtures decorate the default IHost registration with CoordinatedTestHost. Both the captured host and entrypoint see the same decorator. Concurrent stop callers receive one completion task; disposal waits for that task and delegates resource disposal once, including reentrant disposal through DI. Stop failure remains observable and does not skip disposal. Production entrypoint, logging providers, filters and redaction stay unchanged. No ObjectDisposedException is swallowed and EventLog remains enabled.

Deterministic tests cover shared stop completion, stop-before-dispose ordering, propagation of stop failure, and completion with an unpumped single-thread synchronization context. The stop continuation must use ConfigureAwait(false), because synchronous disposal may wait for it. A real factory regression exercises parallel factory teardown while another host continues serving and logging. Full Host and SharedKernel verification must pass with exit code zero, in addition to test counters.

Official sources:

- https://github.com/dotnet/aspnetcore/blob/v10.0.13/src/Mvc/Mvc.Testing/src/DeferredHostBuilder.cs
- https://github.com/dotnet/aspnetcore/blob/v10.0.13/src/Mvc/Mvc.Testing/src/WebApplicationFactory.cs
- https://github.com/dotnet/runtime/blob/v10.0.13/src/libraries/Microsoft.Extensions.Hosting.Abstractions/src/HostingAbstractionsHostExtensions.cs
- https://github.com/dotnet/runtime/blob/v10.0.13/src/libraries/Microsoft.Extensions.Logging.EventLog/src/EventLogLoggerProvider.cs
