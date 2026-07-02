using Roomi.Enums;

namespace Roomi.Services.GameRules;

public class GameRulesFactory : IGameRulesFactory
{
    private readonly IReadOnlyDictionary<GameType, IGameRulesAdapter> _adapters;

    public GameRulesFactory(IEnumerable<IGameRulesAdapter> adapters)
    {
        _adapters = adapters.ToDictionary(adapter => adapter.GameType);
    }

    public IGameRulesAdapter GetAdapter(GameType gameType)
    {
        if (_adapters.TryGetValue(gameType, out var adapter))
        {
            return adapter;
        }

        throw new NotSupportedException($"No rules adapter registered for {gameType}.");
    }
}
