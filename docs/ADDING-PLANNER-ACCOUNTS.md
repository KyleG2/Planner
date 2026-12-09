# Adding a personal Planner account

This guide is for the existing Planner installation on Kyle's VPS. It uses the
account-management tool already included with the deployed personal app. It does
not install software, create a public sign-up page, or require the new person to
join Tailscale. Run the account-changing commands only when you intend to make
the described change to the live personal database.

## How it works

Each person gets a username, a password and their own planner. A new account
starts with an empty planner and its own settings; it does not inherit Kyle's
existing plans. Some reference data, such as routine types and UK bank
holidays, is shared. The separate demo is temporary and does not create a
personal account.

The administrator creates accounts on the server. The website currently has no
self-service registration, password-change or password-reset page. If someone
forgets their password or wants to change it, the administrator must reset it.
Because the administrator enters the password, arrange a secure way to agree on
it with the person; it is not a self-service invitation. Never send a password
in this chat, put it in a command, or write it in a shared document. Use a
unique, strong passphrase: the software requires 12–256 characters.

Account data is separated by ownership controls, but a server or database
administrator can access it. Before inviting other people, explain who operates
the service, what data and backups are kept, and how to request help or removal.

## Before you begin

1. Decide on a unique username, for example `alex`. Use simple letters, numbers,
   hyphens or underscores. In the commands below, replace `alex` with the real
   username each time; it is an example, not a placeholder that must be used.
2. Agree on a strong password privately. The administrator must enter it twice
   on the server. The user will use the same password to sign in.
3. On your Windows PC, connect to your Tailscale network. You need your existing
   `planner_vps` SSH key and permission to use `sudo` on the VPS. The person's
   browser does not need access to your Tailscale network or server.
4. The account tool changes the live personal database. The commands below do
   not require stopping or restarting the app. Do not use `--claim-existing`:
   it is reserved for the original migration, not additional accounts.

## 1. Connect to the server

Open a **normal PowerShell** window on your Windows PC and run:

```powershell
ssh -i "$env:USERPROFILE\.ssh\planner_vps" -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes ubuntu@100.121.225.22
```

This uses your existing private key to connect to the VPS over its Tailscale
address. It requires the server's host key to have already been trusted, as it
was in the previous setup. If asked for the SSH key **passphrase**, enter it in
the terminal; it will not be displayed. If your unlocked SSH agent already has
the key, you may not be prompted. If the connection fails, check that Tailscale
is connected on your PC; do not disable host-key checking to force a connection.

Once connected, the prompt should look similar to `ubuntu@vps-fca57759:~$`.
The remaining commands in this guide are run at that Ubuntu prompt, not in
PowerShell. Keep this interactive terminal open for the password prompts.

## 2. Check that the personal services are running

```bash
systemctl is-active planner-web planner-api mssql-server
```

This checks the personal website, its API and the database server without
changing them. Each should print `active`. If one is not active, stop and
investigate rather than trying to repair it by rerunning the upgrade.

## 3. Create the account

At the Ubuntu prompt, run this example with your chosen username:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py account create alex
```

`sudo` runs the existing administrator tool with the server's permissions;
the tool securely obtains the existing database connection settings and creates
the new account and its separate owner settings. You do not need to type a SQL
password or edit SQL tables. If `sudo` asks for a password, it means your
Ubuntu account password, not the Planner password or SSH key passphrase.

You should then see:

```text
Password (at least 12 characters):
Repeat password:
```

Enter the chosen Planner password at each prompt and press Enter. **Nothing is
shown while you type**, including no asterisks; that is normal. If the two
entries do not match, the command reports an error. On success it prints a line
similar to `create succeeded for alex. Account ID: ...`. The account ID is an
internal identifier; it is not the person's password.

Keep passwords out of command arguments, shell history, screenshots and chat.
Do not use output redirection or a non-interactive SSH command for password
entry: the tool intentionally requires an interactive terminal.

## 4. Let the person sign in

1. Give them the username and the password using an appropriately private
   channel. Never share your SSH key, server credentials or recovery key.
2. Ask them to open <https://kylesplanner.co.uk/Account/Login> and sign in to
   the normal app, rather than starting the temporary demo.
3. Ask them to check that their own planner opens and that they can make a small
   entry. A new planner starts empty. To test separation without showing anyone
   your personal data, you can sign in as yourself in a separate private browser
   window and check that the other person's test entry is not in your planner.
4. Sign out when finished, and close the SSH connection with:

   ```bash
   exit
   ```

   This closes the server shell; it does not stop the website.

## Reset a password

If a person forgets their password or wants a replacement, connect again as
above and run, substituting their actual username:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py account reset-password alex
```

Enter the new password twice at the hidden prompts. This replaces the existing
password and invalidates existing sign-in sessions; it does not erase the
planner. Tell the user to sign in again with the new password. The app does not
currently provide a page for the person to change the password themselves.

## Temporarily disable or re-enable an account

To revoke the person's access, run:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py account disable alex
```

This disables sign-in and invalidates existing sessions. It does not delete the
account or its planner data. The history worker processes enabled accounts, so
automatic daily captures do not continue for an account while it is disabled.

To restore access later, run:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py account enable alex
```

The person can then sign in with their existing password unless it has been
reset. These commands are for access control, not a complete data-deletion or
backup-removal procedure.

## Troubleshooting

- **Username already exists:** choose another username, or reset the existing
  account's password if it is the correct account. Do not create an account by
  manually inserting database rows.
- **Passwords did not match or do not meet the length requirement:** rerun the
  appropriate command in an interactive terminal and carefully type the same
  12–256-character password twice. A successful creation is confirmed by the
  success message; if the result is uncertain, check before retrying.
- **The person cannot sign in:** verify they are using the normal login page,
  the correct username and the latest password. Five failed attempts can lock
  the account for 15 minutes. Wait before retrying, or reset the password if
  necessary. Resetting clears the lockout and existing sessions.
- **`sudo` or SSH access fails:** check your own access and Tailscale connection.
  Do not share your keys or open database access to the internet. Stop and seek
  help if a host-key warning appears.
- **A command reports an unexpected database or provisioning error:** stop and
  investigate before retrying. Share only the error text after checking that it
  contains no passwords, connection strings or personal data.

Related project documentation: [account design and isolation](../ACCOUNT-SETUP.md)
and [server deployment guide](../deploy/README.md).
