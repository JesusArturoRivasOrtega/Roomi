using Roomi.Enums;

namespace Roomi.Services.GameRules;

public interface IGameRulesFactory
{
    IGameRulesAdapter GetAdapter(GameType gameType);
}
