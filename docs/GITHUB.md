# Eigenes Repository hochladen

Das neue Git-Repository beginnt in diesem Ordner. Ein Remote wird erst eingerichtet, wenn Account und Repository feststehen. Es wurden keine Dateien auf GitHub veröffentlicht.

Vor dem Upload:

```powershell
git status --short
git ls-files
git check-ignore .local/workspaces/default/last-session.json
```

Die Dateiliste darf keine `.local`-Daten, Spiel-EXE, privaten Routen unter `scripts/caves`, Logs, Zugangsdaten oder Diagnosearchive enthalten. Der MoonSharp-Interpreter ist eine ausdrücklich mitgelieferte Abhängigkeit mit Lizenz und Prüfsumme, keine Spielbinärdatei.

Ein leeres Repository `TibiaScape-Bot` im gewünschten GitHub-Account anlegen. Den Remote mit dessen tatsächlicher Adresse setzen und den lokalen Stand pushen:

```powershell
git remote add origin https://github.com/DEIN-ACCOUNT/TibiaScape-Bot.git
git push -u origin main
```

Falls noch kein Commit existiert: `git add .` und `git commit -m "Extract standalone bot and streamline setup workflow"` ausführen. Für eine öffentliche Freigabe die Lizenz des eigenen Codes ausdrücklich auswählen; die Auslagerung hat keine neue Lizenz erteilt. Die Dateien unter `vendor` behalten ihre eigenen Lizenzbedingungen.
