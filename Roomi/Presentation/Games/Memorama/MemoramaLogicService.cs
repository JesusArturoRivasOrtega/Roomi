using CommunityToolkit.Mvvm.ComponentModel;

namespace Roomi.Presentation.Games.Memorama;

public partial class MemoramaCard : ObservableObject
{
    public int Index { get; }
    public string Key { get; }
    public string ImageSource { get; }

    [ObservableProperty] private bool isFlipped;
    [ObservableProperty] private bool isMatched;

    public MemoramaCard(int index, string key, string imageSource)
    {
        Index = index;
        Key = key;
        ImageSource = imageSource;
    }
}

public class MemoramaLogicService
{
    private static readonly (string Key, string Image)[] CardAssets =
    [
        ("smile", "memo_icon_smile.png"),
        ("sad", "memo_icon_sad.png"),
        ("controller", "memo_icon_controller.png"),
        ("boat", "memo_icon_boat.png"),
        ("car", "memo_icon_car.png"),
        ("rocket", "memo_icon_rocket.png"),
        ("guitar", "memo_icon_guitar.png"),
        ("pizza", "memo_icon_pizza.png"),
        ("trophy", "memo_icon_trophy.png"),
        ("heart", "memo_icon_heart.png"),
        ("robot", "memo_icon_robot.png"),
        ("star", "memo_icon_star.png"),
        ("bird", "sprite_bird_blue.png"),
        ("tank", "sprite_tank_player.png")
    ];

    public List<MemoramaCard> GenerateCards(int pairs = 8)
    {
        pairs = Math.Clamp(pairs, 2, CardAssets.Length);
        var assets = CardAssets.Take(pairs).SelectMany(card => new[] { card, card }).ToList();
        var rng = new Random();
        for (int i = assets.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (assets[i], assets[j]) = (assets[j], assets[i]);
        }

        return assets.Select((asset, index) => new MemoramaCard(index, asset.Key, asset.Image)).ToList();
    }

    public List<MemoramaCard> GenerateFromKeys(string[] keys)
    {
        return keys.Select((key, index) =>
        {
            var asset = CardAssets.FirstOrDefault(a => a.Key == key);
            return new MemoramaCard(index, asset.Key, asset.Image);
        }).ToList();
    }

    public bool IsMatch(MemoramaCard a, MemoramaCard b) =>
        a.Key == b.Key && a.Index != b.Index;

    public bool IsGameOver(List<MemoramaCard> cards) =>
        cards.All(c => c.IsMatched);
}
