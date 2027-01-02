namespace ProjectForge.Editor;

/// <summary>Find actual authoring routes by player intent, exact selected object and observed readiness, without mutating project data.</summary>
internal static class GameSystemDiscovery
{
    internal enum FilterState { All,Available,Linked,Blocked }
    internal static bool Linked(GameSystemsWindow.Target t)=>t.Node.HasValue||t.OpenHud||t.QuestScreen is not null||t.ExistingWizard||t.ActionEntry.HasValue||t.LocateOnly;
    internal static bool MatchesState(GameSystemsWindow.Target t,FilterState state)=>state switch
    {
        FilterState.Available=>t.Available,
        FilterState.Linked=>Linked(t),
        FilterState.Blocked=>!t.Available,
        _=>true
    };
    private static string Aliases(GameSystemsWindow.SystemKind kind)=>kind switch
    {
        GameSystemsWindow.SystemKind.Player=>"персонаж движение управление камера ходить прыгать player character movement camera controls",
        GameSystemsWindow.SystemKind.Objects=>"создать объект спрайт импорт стена декорация препятствие свет частицы object sprite import wall decoration obstacle light particles",
        GameSystemsWindow.SystemKind.TriggerZone=>"триггерная зона область вход выход датчик trigger zone area sensor enter exit",
        GameSystemsWindow.SystemKind.Checkpoint=>"сохранение контрольная точка чекпоинт восстановление checkpoint save restore",
        GameSystemsWindow.SystemKind.LevelMap=>"карта сцены уровень портал переход start scene level map portal transition",
        GameSystemsWindow.SystemKind.Items=>"предметы валюта деньги монеты золото каталог ресурсы материалы item currency money coin gold catalog materials",
        GameSystemsWindow.SystemKind.Defaults=>"параметры начальные значения стартовые деньги health defaults shared parameters starting",
        GameSystemsWindow.SystemKind.Inventory=>"инвентарь сумка рюкзак аптечка расходник использование inventory backpack bag consumables use",
        GameSystemsWindow.SystemKind.Gear=>"экипировка снаряжение одежда броня слот скорость equipment gear armor loadout",
        GameSystemsWindow.SystemKind.SharedLoadout=>"переход уровень другая сцена общий инвентарь экипировка перенос shared cross scene inventory equipment",
        GameSystemsWindow.SystemKind.Dialogue=>"диалог реплика разговор общение ответы выбор npc dialogue dialog conversation reply choice",
        GameSystemsWindow.SystemKind.DialogueLibrary=>"библиотека сохранённые диалоги шаблоны reuse dialogue library templates",
        GameSystemsWindow.SystemKind.Shop=>"торговля магазин купить продажа торговец мерчант цена деньги trade shop merchant buy sell price",
        GameSystemsWindow.SystemKind.CraftStation=>"крафт мастерская рецепт создание предметов изготовление ресурсы материалы верстак crafting craft workshop recipe build material",
        GameSystemsWindow.SystemKind.Storage=>"хранилище сундук контейнер склад положить забрать chest storage container deposit withdraw",
        GameSystemsWindow.SystemKind.Loot=>"лут добыча выпадение награда предмет случайность loot drop award reward random",
        GameSystemsWindow.SystemKind.Breakable=>"разрушение ломать разрушаемые объекты прочность breakable destructible destroy scenery",
        GameSystemsWindow.SystemKind.Npc=>"нпс npc персонаж противник патруль маршрут character patrol enemy actor",
        GameSystemsWindow.SystemKind.NpcContact=>"контакт взаимодействие близость дистанция npc contact proximity interaction",
        GameSystemsWindow.SystemKind.NpcRelationship=>"отношения репутация дружественность флаг npc relationship reputation friendliness",
        GameSystemsWindow.SystemKind.NpcHealth=>"здоровье хп очки состояние поражение npc health hp state",
        GameSystemsWindow.SystemKind.Progression=>"опыт прокачка уровень развитие характеристики навыки progression xp level skill stats",
        GameSystemsWindow.SystemKind.Quest=>"квест задание цель поручение награда этап quest objective mission task reward",
        GameSystemsWindow.SystemKind.QuestEdit=>"квест редактирование задание этап задача quest edit objective mission",
        GameSystemsWindow.SystemKind.QuestJournal=>"журнал список заданий прогресс квесты quest journal tracking log",
        GameSystemsWindow.SystemKind.Day=>"время суток день ночь свет освещение солнце day night time light",
        GameSystemsWindow.SystemKind.Weather=>"погода дождь снег декорации частицы weather rain snow environment particles",
        GameSystemsWindow.SystemKind.SharedSwitch=>"переключатель рычаг кнопка флаг состояние toggle switch lever flag",
        GameSystemsWindow.SystemKind.ProgressZone=>"полоса прогресс накопление зона удержание progress hold zone counter",
        GameSystemsWindow.SystemKind.TimedActivation=>"таймер задержка время временное включение timed activation delay countdown timer",
        GameSystemsWindow.SystemKind.LockedPortal=>"закрытый портал дверь ключ переход условие locked portal door key transition",
        GameSystemsWindow.SystemKind.ChoicePortal=>"развилка выбор маршрута переход сцена choice portal branch route scene",
        GameSystemsWindow.SystemKind.CompositeGate=>"условия цель несколько проверок AND OR composite gate objective conditions",
        GameSystemsWindow.SystemKind.RepeatableExchange=>"обмен предметы валюта обменник повторяемый repeatable exchange barter trade",
        GameSystemsWindow.SystemKind.SceneSignals=>"сигнал триггер событие зона кнопка клавиша декорация signal trigger event zone key button",
        GameSystemsWindow.SystemKind.PlayerObjectAction or GameSystemsWindow.SystemKind.PlayerObjectActionEdit=>"взаимодействие действие на объект объект расстояние ввод interaction object action range input",
        GameSystemsWindow.SystemKind.Hud=>"интерфейс hud меню кнопка текст полоса индикатор ui interface menu bar button",
        GameSystemsWindow.SystemKind.Graph=>"граф логика визуальное программирование события правила graph logic visual scripting event rule",
        GameSystemsWindow.SystemKind.Run=>"запуск тест играть предпросмотр f5 run play preview",
        GameSystemsWindow.SystemKind.Export=>"экспорт сборка готовая игра выпуск game.exe export build publish",
        GameSystemsWindow.SystemKind.Controls=>"управление клавиши кнопки карта конфликт ввод controls keyboard key input map conflict",
        GameSystemsWindow.SystemKind.Briefing=>"начало игры цель инструктаж задание описание briefing introduction instructions objective start",
        GameSystemsWindow.SystemKind.Ending=>"конец игры победа поражение финал сообщения ending victory defeat win lose result",
        _=>""
    };
    internal static GameSystemsWindow.SystemRow[] Filter(IEnumerable<GameSystemsWindow.SystemRow> rows,string query,string? group,FilterState state,GameSystemsWindow.SystemKind[]? path=null,Guid? entity=null)
    {
        string Normalize(string s)=>s.Replace('ё','е').Replace('Ё','Е');
        string[] words=Normalize(query.Trim()).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        bool ContainsAll(string text,IEnumerable<string> terms)=>terms.All(w=>Normalize(text).Contains(w,StringComparison.CurrentCultureIgnoreCase));
        string Common(GameSystemsWindow.SystemRow r)=>r.Title+" "+r.Group+" "+r.Summary+" "+Aliases(r.Kind);
        // Keep the remaining query words separate from the exact object name. A name cannot satisfy a mechanic intent.
        IEnumerable<(string[] Terms,int NameLength,bool ObjectAtEnd)> IntentTerms(GameSystemsWindow.Target t)
        {
            if(t.Entity is null||words.Length<2)yield break;
            string[] name=Normalize(t.Label.Split(" · ",2,StringSplitOptions.None)[0]).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            if(name.Length==0||name.Length>=words.Length)yield break;
            for(int i=0;i<=words.Length-name.Length;i++)
                if(name.SequenceEqual(words.Skip(i).Take(name.Length),StringComparer.CurrentCultureIgnoreCase))
                    yield return (words.Take(i).Concat(words.Skip(i+name.Length)).ToArray(),name.Length,i+name.Length==words.Length);
        }
        bool WholeWords(string common,string[] terms)
        {
            var tokens=System.Text.RegularExpressions.Regex.Split(Normalize(common),@"[^\p{L}\p{N}_]+").ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            return terms.All(tokens.Contains);
        }
        var eligible=rows.Where(r=>(group is null||r.Group==group)&&(path is null||path.Contains(r.Kind))).Select(r=>
            r with{Targets=r.Targets.Where(t=>(entity is null||t.Entity==entity)&&MatchesState(t,state)).ToArray()}).Where(r=>r.Targets.Length>0).ToArray();
        // Full-word mechanic intent wins over incidental substrings ("shop" does not mean "workshop").
        // Broad aliases can still intentionally match several mechanics; partial search still works where no exact word exists.
        // If both words are also object names, prefer the longer name and conventional "mechanic object" order.
        var exact=eligible.Select(r=>{
            string common=Common(r);return (Row:r,Targets:r.Targets.Select(t=>(Target:t,Score:IntentTerms(t)
                .Select(intent=>{int match=WholeWords(common,intent.Terms)?2:ContainsAll(common,intent.Terms)?1:0;
                    return match==0?0:match*1000+intent.NameLength*2+(intent.ObjectAtEnd?1:0);}).DefaultIfEmpty(0).Max())).ToArray());
        }).ToArray();
        int best=exact.SelectMany(r=>r.Targets).Select(t=>t.Score).DefaultIfEmpty(0).Max();
        bool named=eligible.Any(r=>r.Targets.Any(t=>IntentTerms(t).Any()));
        var filtered=named?exact.Select(r=>r.Row with{Targets=r.Targets.Where(t=>best>0&&t.Score==best).Select(t=>t.Target).ToArray()}):
            eligible.Select(r=>r with{Targets=r.Targets.Where(t=>ContainsAll(Common(r)+" "+t.Label,words)).ToArray()});
        filtered=filtered.Where(r=>r.Targets.Length>0);
        return (path is null?filtered:filtered.OrderBy(r=>Array.IndexOf(path,r.Kind))).ToArray();
    }
}
