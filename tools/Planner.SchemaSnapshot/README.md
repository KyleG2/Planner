# Schema-only inspection

This local administrator utility extracts SQL metadata to a new DACPAC without publishing,
altering a database, exporting table rows, or putting the administrator connection in the
command line. It reads `PLANNER_ADMIN_CONNECTION` and `PLANNER_DATABASE` from its environment.
It permits only the reviewed local encrypted personal database connection, or an integrated
security connection to the specifically named synthetic LocalDB acceptance fixture.

Give it an absolute output path to a new `.dacpac` inside an existing private directory. On
Unix it requires no group or other access to the directory and creates the file mode 0600.
It refuses to overwrite an existing file. On failure, preserve the incomplete output for
inspection and use a new path. Schema definitions and object names can be sensitive: keep
the output private, never paste it into chat, and don't commit it to the repository.
On the VPS, keep the tool and snapshots outside `/var/lib/planner`: the existing backup
process archives that entire state directory, so placing inspection packages there makes every
automatic backup larger. Use a new root-only directory outside the backup scope instead.

The extractor explicitly selects no tables and disables extraction of all table data. Its
synthetic LocalDB verification should check that the DACPAC contains `model.xml`, metadata,
and no table-data files, and that rerunning with the same output refuses to overwrite it.
An extracted schema is an inspection aid, not a backup or a reviewed migration. Any eventual
upgrade must be independently reviewed and rehearsed against an isolated restored copy.
