# ADR 0008 — Native RabbitMQ outbox adapter

Accepted 2026-12-01 for NFR-07 remediation. Supersedes the MassTransit selection in ADR 0001 and stage 3: use already pinned open-source RabbitMQ.Client 7.3.0 instead of commercially licensed MassTransit 9. No deployed producers require compatibility.

Wire version 1 is UTF-8 JSON of existing OutboxMessage. AMQP type govcloud.outbox.v1, content-type application/json, persistent delivery, MessageId and traceId header. Durable topic exchange govcloud.events routes on stable envelope Type, including contract.ended. Await tracked publisher confirms and mandatory returns with bounded timeout before marking published. Unknown unbound messages remain pending, never silently discarded; bindings must exist before production publishing.

Durable govcloud.identity.contract-ended queue binds contract.ended only. Malformed envelopes go to durable .invalid dead-letter queue. Manual ack follows successful idempotent business handling. Transient failures requeue after five seconds; channel failures reconnect with delay; prefetch one. Scoped async-disposable transport lazily opens one channel/connection per batch. Existing five-attempt exhaustion requires explicit operator inspection/replay after correcting failure; durable inbox remains deferred.
