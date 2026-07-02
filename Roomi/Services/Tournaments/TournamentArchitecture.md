# Sistema modular de torneos Roomi

## Arquitectura

El torneo no conoce las reglas internas de cada juego. La orquestacion queda asi:

```text
TournamentManager
  TournamentService
  MatchService
  RankingService
  FirebaseTournamentRepository
  GameRulesFactory
    IGameRulesAdapter por juego
```

Responsabilidades:

- `TournamentService`: crea torneos, une jugadores, inicia torneos, cancela y prepara estado inicial.
- `MatchService`: genera partidas, inicia partidas, recibe resultados, maneja abandono/desconexion y avanza rondas.
- `RankingService`: calcula ranking por score, victorias, tiempo, errores e intentos.
- `FirebaseTournamentRepository`: unica puerta de lectura/escritura a Firestore y Realtime Database.
- `IGameRulesAdapter`: encapsula reglas de victoria, score, empate, abandono, desconexion y validacion por juego.

## Carpetas

```text
/Enums
/Models
/Services/Firebase
/Services/Tournaments
/Services/GameRules
/ViewModels
/Views
```

La app existente usa tambien `Data`, `Core` y `Presentation`. La nueva capa queda separada para que puedas migrar pantallas poco a poco.

## Firebase

Firestore recomendado:

```text
tournaments/{tournamentId}
tournamentPlayers/{tournamentId}/players/{playerId}
tournamentMatches/{tournamentId}/matches/{matchId}
tournamentResults/{tournamentId}/results/{resultId}
tournamentRankings/{tournamentId}/players/{playerId}
```

Realtime Database recomendado para partidas vivas:

```text
gameSessions/{gameType}/{matchId}
```

Documento `tournaments/{tournamentId}`:

```json
{
  "id": "abc",
  "name": "Copa Roomi",
  "creatorUserId": "uid1",
  "gameType": "Gato",
  "tournamentType": "BestOfThree",
  "gameMode": "Mixed",
  "maxPlayers": 16,
  "currentPlayers": 8,
  "status": "Active",
  "createdAt": "2026-05-21T00:00:00Z",
  "startAt": "2026-05-21T00:05:00Z",
  "endAt": null,
  "winnerId": null,
  "rules": {
    "timeLimitSeconds": 300,
    "turnTimeLimitSeconds": 20,
    "maxAttempts": 1,
    "bestOf": 3,
    "scoreMode": "win_draw_loss",
    "tieBreaker": "best_of_three_then_draw"
  }
}
```

## Reglas por juego

- Gato: 1 vs 1, tiempo por turno, mejor de 3, empate permitido, abandono pierde.
- Timbiriche: 1 vs 1, gana mas cuadros, empate por menor tiempo o partida extra.
- Flappy Bird: score individual, intentos limitados, score maximo validado por tiempo.
- Tanks: 1 vs 1 realtime, gana por destruccion, vida restante o dano causado.
- Memorama: score `max(0, 1000 - timeUsed - errors * 10)`, desempate por menor tiempo.
- WordSearch: score por palabras encontradas menos errores, desempate por tiempo.
- Sudoku: solo acepta resultados correctos, dificultad multiplica score, desempate por tiempo.
- AirHockey: 1 vs 1 realtime, gana quien llega a goles objetivo o tiene mas goles al final.
- Chess: 1 vs 1 realtime, jaque mate, rendicion, tiempo o tablas; desconexion tiene ventana de reconexion.

## Seguridad

Validaciones actuales en cliente/servicio:

- El resultado solo puede enviarlo el usuario autenticado que coincide con `PlayerId`.
- El jugador debe pertenecer al match.
- El torneo debe estar activo para aceptar resultados.
- Se rechazan resultados duplicados por `matchId/playerId/attempt`.
- Se valida maximo de intentos.
- Se validan tiempos minimos/maximos por juego.
- Se validan scores imposibles por adaptador.
- Abandono marca derrota.
- Desconexion marca estado `Disconnected` con fecha y jugador.

Para produccion competitiva, mueve las validaciones finales a Cloud Functions o a un servidor autoritativo:

- Verificar ID token de Firebase Auth.
- Recalcular score del lado servidor.
- Bloquear escrituras directas a `tournamentResults` desde cliente.
- Usar transacciones para cupos y resultados.
- Firmar sesiones individuales con `attemptId`.
- Guardar `startedAt` y `finishedAt` por intento.
- Comparar resultado contra eventos de `gameSessions`.

## Tiempo real

Para Gato, Timbiriche, Tanks, AirHockey y Chess:

- Guardar estado vivo en `gameSessions/{gameType}/{matchId}`.
- Guardar `turn`, `version`, `lastMoveAt`, `players`, `status`.
- Aplicar movimientos con version monotona para evitar doble jugada.
- Persistir resultado final en Firestore solo al cerrar el match.
- En desconexion, guardar `disconnectedPlayerId` y `reconnectDeadlineUtc`.

## Juegos por score

Para Flappy, Memorama, WordSearch y Sudoku:

- Crear un match por jugador o intento.
- Registrar inicio del intento antes de jugar.
- Enviar resultado con score, tiempo, errores e intentos.
- Ordenar ranking por score desc, wins desc, draws desc, tiempo asc, errores asc, intentos asc.
- Rechazar resultados que no cumplan formulas del adapter.

## Pantallas recomendadas

1. Torneos disponibles: lista, filtros por juego, estado y cupo.
2. Crear torneo: juego, tipo, modo, reglas, cupos, privacidad.
3. Detalle del torneo: reglas, jugadores, estado, boton unir/iniciar.
4. Sala de espera: jugadores, ready state, chat opcional, countdown.
5. Partida: carga el juego con `tournamentId` y `matchId`.
6. Resultados: resumen del match, razon, scores y acciones.
7. Ranking: posiciones, score, victorias, tiempo, errores.
8. Historial: partidas terminadas y auditoria de resultados.

## Flujo completo

1. Usuario crea torneo con `TournamentService.CreateTournamentAsync`.
2. Otros usuarios entran con `JoinTournamentAsync`.
3. Creador inicia con `StartTournamentAsync`.
4. `MatchService.GenerateMatchesAsync` crea ronda 1.
5. Cada partida se inicia con `StartMatchAsync`.
6. Juego realtime escribe estado en `gameSessions`; juego por score solo envia final.
7. Juego manda `TournamentResult` con `SubmitResultAsync`.
8. Adapter valida resultado y calcula score/ganador.
9. `MatchService` cierra match, guarda historial y actualiza ranking.
10. Si termina la ronda, se generan desempates, siguiente ronda o ganador final.
11. `RankingService.CalculateRankingAsync` recalcula posiciones.
12. Torneo termina con `Status = Finished`, `WinnerId` y `EndAt`.
