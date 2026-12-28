using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     Generates a human-readable profile name at the same time as the voice.
///     Names are intentionally independent from Silero's technical speaker ids
///     and are unique among the account's currently available cards.
/// </summary>
public static class VoiceProfileNameGenerator
{
    public const string PresetBaseName = "Голос";

    private static readonly string[] Names =
    {
        "Бархат ночи", "Свет зари", "Шёпот ветра", "Тень луны", "Бриз моря",
        "Звук дождя", "Дым костра", "Вкус мёда", "Цвет янтаря", "Пыль звёзд",
        "Голос леса", "Песня ручья", "Звон росы", "Вздох осени", "След зимы",
        "Волна лета", "Искра утра", "Нить заката", "Краски вечера", "Полночь",
        "Тишина", "Эхо", "Омут", "Сумрак", "Рассвет",
        "Ветер", "Вечер", "Прилив", "Шёлк", "Волна",
        "Дым", "Янтарь", "Иней", "Шёпот", "Свет",
        "Дождь", "Песок", "Бархат", "Гром", "Соль",
        "Роса", "Берег", "Чай", "Туман", "Сад",
        "Осень", "Лес", "Закат", "Бриз", "Ночь",
        "Заря", "Ручей", "Огонь", "Лёд", "Мёд",
        "Звезда", "Луна", "Солнце", "Пыль", "Волна тишины",
        "Голос утра", "Дыхание моря", "Отблеск заката", "Тень облака",
    };

    public static string Generate(Random rng, IEnumerable<string> usedNames)
    {
        var used = new HashSet<string>(usedNames, StringComparer.OrdinalIgnoreCase);
        var available = Names.Where(name => !used.Contains(name)).ToArray();
        if (available.Length > 0)
            return available[rng.Next(available.Length)];

        // The active card set is normally far smaller than the name pool.  This
        // fallback only matters for accounts with a very large history.
        var fallback = Names[rng.Next(Names.Length)];
        var suffix = used.Count + 1;
        return $"{fallback} {suffix}";
    }
}
