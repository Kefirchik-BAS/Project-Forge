using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    // Alternative search phrases describe existing operations. They never assign property values.
    private static string SearchPhrases(string type) => type switch
    {
        GraphNodeTypes.Message => "показать сообщение|вывести текст|показать подсказку|show message|display text",
        GraphNodeTypes.MessageInt => "показать число|вывести значение переменной|show number|display variable",
        GraphNodeTypes.ClearMessage => "скрыть сообщение|убрать текст|hide message",
        GraphNodeTypes.SetTint => "изменить цвет объекта|перекрасить спрайт|сменить цвет спрайта|change object color|tint sprite",
        GraphNodeTypes.SetOpacity => "изменить прозрачность|сделать прозрачным|change opacity",
        GraphNodeTypes.SetMirror => "отразить спрайт|отразить объект|зеркально|flip sprite",
        GraphNodeTypes.FollowCamera => "камера следует за объектом|следить за игроком|follow object",
        GraphNodeTypes.ParticleBurst => "выпустить частицы|запустить частицы|emit particles",
        GraphNodeTypes.SetLightColor => "изменить цвет света|change light color",
        GraphNodeTypes.SetVisible => "спрятать объект|скрыть объект|показать объект|hide object|show object",
        GraphNodeTypes.SetHudVisible => "открыть HUD|закрыть HUD|показать интерфейс|скрыть интерфейс|show UI|hide UI",
        GraphNodeTypes.SetHudText => "изменить текст HUD|сменить надпись|change HUD text",
        GraphNodeTypes.ChangeHealth => "нанести урон|отнять здоровье|восстановить здоровье|вылечить игрока|deal damage|heal player",
        GraphNodeTypes.AddInt => "увеличить переменную|добавить очки|прибавить к счётчику|increase variable|add points",
        GraphNodeTypes.SubtractInt => "уменьшить переменную|вычесть очки|отнять очки|decrease variable|subtract points",
        GraphNodeTypes.SetInt => "задать переменную|изменить значение переменной|set variable",
        GraphNodeTypes.RandomInt => "случайное число|random number",
        GraphNodeTypes.BranchIntGe => "не меньше|больше или равно|как минимум|>=|at least|greater than or equal",
        GraphNodeTypes.BranchIntGt => "больше|строго больше|greater than",
        GraphNodeTypes.BranchIntLe => "не больше|меньше или равно|не более|<=|at most|less than or equal",
        GraphNodeTypes.BranchIntLt => "меньше|строго меньше|less than",
        GraphNodeTypes.BranchIntEq => "равно|равны|совпадает|==|equals",
        GraphNodeTypes.BranchIntNe => "не равно|не совпадает|!=|not equal",
        GraphNodeTypes.BranchDistance2D => "проверить расстояние|проверить дистанцию|check distance",
        GraphNodeTypes.PlayAudio => "проиграть звук|включить звук|play sound",
        GraphNodeTypes.StopAudio => "остановить звук|stop sound",
        GraphNodeTypes.ChangeScene => "перейти на уровень|сменить уровень|change level",
        GraphNodeTypes.Start => "начало игры|когда игра началась|game start",
        GraphNodeTypes.KeyDown => "при нажатии клавиши|нажать клавишу|key press",
        GraphNodeTypes.KeyUp => "отпустить клавишу|при отпускании клавиши|key release",
        GraphNodeTypes.UiClick => "нажатие кнопки|клик по кнопке|button click",
        GraphNodeTypes.Timer => "по таймеру|каждые несколько секунд|timer",
        GraphNodeTypes.TriggerEnter => "войти в зону|вход в триггер|enter zone",
        GraphNodeTypes.TriggerExit => "выйти из зоны|выход из триггера|leave zone",
        GraphNodeTypes.EmitUserEvent => "вызвать событие|запустить событие|trigger event",
        _ => ""
    };

    // Preserve catalogue order on ties. A full name, identifier or phrase wins over incidental words.
    private static PaletteChoice[] SearchPalette(IEnumerable<PaletteChoice> source,string? search)
    {
        var terms=(search??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(terms.Length==0)return source.ToArray();
        string query=string.Join(" ",terms);
        bool Exact(string value)=>value.Length==query.Length&&ContainsPaletteTerm(value,query);
        int Rank(PaletteChoice item)
        {
            if(Exact(item.Label)||Exact(item.Type)||Exact(item.ReadyKey??"")||
                item.Function is {} named&&(Exact(named.Name)||Exact(named.Id.ToString("D"))))return 0;
            if(item.Function is {} function)
                return terms.All(t=>ContainsPaletteTerm(item.Label,t)||FunctionMatchesTerm(function,t)||
                    item.Ready is not null&&(ContainsPaletteTerm(item.ReadyKey??"",t)||ContainsPaletteTerm(T("GraphFunctionLibraryBuiltIn"),t))||
                    item.Ready is null&&ContainsPaletteTerm(item.Type,t))?2:-1;
            var phrases=SearchPhrases(item.Type);
            if(phrases.Length>0&&phrases.Split('|').Any(Exact))return 1;
            if(terms.All(t=>ContainsPaletteTerm(item.Label,t)))return 2;
            var purpose=GraphNodePurposeCatalog.Describe(item.Type);
            return terms.All(t=>ContainsPaletteTerm(item.Label,t)||ContainsPaletteTerm(item.Type,t)||
                ContainsPaletteTerm(purpose,t)||ContainsPaletteTerm(phrases,t))?3:-1;
        }
        return source.Select(item=>(item,rank:Rank(item))).Where(x=>x.rank>=0)
            .OrderBy(x=>x.rank).Select(x=>x.item).ToArray();
    }
}
