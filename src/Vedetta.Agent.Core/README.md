# Vedetta.Agent.Core (netstandard2.0)
Logica dell'agent che non dipende da Windows: unione della configurazione, mapping dei dati raccolti (da dati già estratti a contratti), coda offline, pianificazione dei collettori, calcolo dei tentativi. Si testa su Linux (vedi D-12). `Vedetta.Agent` contiene solo il codice che chiama Windows (servizio, WMI/CIM, registro, PowerShell).
