# FFG Live 4.0 beta 1

FFG prova a rendere più fluido il movimento nei giochi senza generazione dei fotogrammi integrata. Confronta due immagini consecutive e calcola quelle intermedie. Il gioco continua a elaborare i comandi alla sua velocità originale. La cattura e l’attesa del fotogramma successivo aumentano il ritardo.

**Stato della beta** — La demo e i test sintetici hanno funzionato sulla RTX 5070. Nel sistema di prova Windows ha negato la cattura e le scorciatoie globali. Manca una verifica completa su giochi reali per questa versione.

## Prima prova

1. Estrai lo ZIP. Avvia `FFG-Live.exe` come utente normale. Il file è privo di firma digitale. Se hai dubbi puoi esaminare e compilare i sorgenti con `build.cmd`.
2. Parti da **2×**, profilo **Bilanciato**, luminosità 100%. Prova **Leggero** se la GPU è già molto occupata.
3. Seleziona **Prova demo**. Spazio alterna il confronto, Esc chiude la demo. La demo SDR non richiede la cattura di altre finestre.
4. Apri un gioco per giocatore singolo in finestra o senza bordi. Per il confronto disattiva la generazione dei fotogrammi interna. Prova con 30 FPS stabili a 60 Hz oppure 60 FPS a 120 Hz.
5. Nel gioco premi **Ctrl + F8**. In alternativa clicca **Avvia tra 5 s** e passa al gioco prima della fine del conto alla rovescia. Verrà acquisita la finestra in primo piano. **Ferma** annulla l’avvio.
6. Per interrompere usa **Ctrl + F9** o **Alt + Tab**. Spostare o ridimensionare la finestra interrompe la sessione. In caso di schermo nero cambia finestra.

## Regolazioni

- **Ctrl + F5** alterna il confronto. A sinistra vedi la cattura di partenza e a destra il risultato. Entrambe le metà passano per la cattura di Windows.
- **Ctrl + F6 / F7** diminuisce o aumenta di 5 punti il valore RGB della sovrapposizione. Per ripristinarlo premi il pulsante 100%. Il monitor rimane invariato.
- **HDR** è sperimentale. Provalo se Windows usa HDR sullo schermo del gioco. Il formato a 16 bit è stato inizializzato in prova, ma la fedeltà dei colori in HDR resta da controllare.
- **Limite obiettivo** riduce il numero di fasi per intervallo. Con 60 FPS e limite 144 si arriva al massimo a 2×. Non è un limitatore degli FPS del gioco.
- **20× MEME** è una prova estrema. Le fasi in ritardo vengono saltate. Gli invii indicati a fine sessione possono superare i fotogrammi effettivamente mostrati.
- Se le scorciatoie sono occupate, imposta luminosità e confronto prima dell’avvio. Il timer richiede comunque il permesso di cattura.

## Compatibilità

Destinato a Windows 10 versione 2004 o successiva e Windows 11 x64, .NET Framework 4.8 e Direct3D livello 11_0. Le prestazioni delle schede più vecchie restano da verificare. Nessuna garanzia per giochi con anti-cheat, finestre protette o schermo intero esclusivo. Rispetta le regole del gioco. Se la cattura è vietata, fermati.

Le scie restano possibili su erba, acqua, bordi sottili e indicatori in movimento. Prova prima 2× e lascia margine alla GPU. I profili più pesanti possono peggiorare la fluidità.

Tutto viene elaborato localmente. Non vengono salvati video. Per segnalare problemi basta indicare gioco, GPU, risoluzione, Hz, impostazioni usate ed eventuale codice di errore. Evita dati personali.

