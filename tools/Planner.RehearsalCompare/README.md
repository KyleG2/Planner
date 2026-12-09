# Rehearsal value comparison

This utility restores a retained backup into a new restricted rehearsal database and compares
the original Planning and Identity table columns against a migrated restricted copy. It uses the
owner session context and verifies that the owners examined cover the physical rows in each copy.
Original values are compared as binary representations, including account fields; values and
credentials are not printed or exported. New tables and columns are outside the comparison.

The utility refuses live database targets, remote SQL connections and existing baseline files.
It retains the baseline and backup, checks available disk space, and fails closed when it cannot
cover or compare the original tables. A successful comparison does not replace sign-in, workflow,
security and deployment acceptance tests. Linux execution is through the verified private wrapper.
