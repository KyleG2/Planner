# Isolated rehearsal configuration check

The checker reads one secret-bearing JSON configuration from standard input and accepts only
the reviewed loopback web/API endpoints, a separately named `*_AppTest` database, matching
planning and Identity SQL connections with verified TLS, and a separate key-ring path. It prints
only success or failure, never credentials or configuration values.

This is a preparation safeguard, not a runnable application harness. The future launcher must
also verify the actual loaded configuration, isolate the database and process environment, manage
service shutdown, and validate the SSH-tunnelled browser flow before personal credentials are used.
