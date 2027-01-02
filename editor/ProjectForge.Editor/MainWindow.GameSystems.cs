using Avalonia.Interactivity;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Central discovery of real authoring tools, with exact scene identity and existing HUD/graph evidence.</summary>
    private bool CanOpenGameSystems()=>CanOpenSessionDefaults()&&CanUseResources()&&_currentScene is {} s&&ScenePrimitives3D.Read(s).Length==0;

    private async void OnGameSystemsClick(object? sender,RoutedEventArgs args)=>await OpenGameSystemsAsync();
    private async Task OpenGameSystemsAsync(Guid? objectScope=null)
    {
        if(!CanOpenGameSystems()||_currentProject is not {} project||_currentScene is not {} scene)return;
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        if(objectScope is Guid scoped&&(_selectedEntityId!=scoped||_groupSelection.Length>1))return;
        var revision=_savedSceneRevision;
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&revision==_savedSceneRevision&&
            (!objectScope.HasValue||_selectedEntityId==objectScope&&_groupSelection.Length<=1);
        SceneGraphSource? source;ProjectSharedKeyReport report;ForgeSceneManifest[] catalog;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=revision};
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,catalog);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GameSystemsTitle"),error);return;}
        finally{_confirming=false;}
        if(!Current()||!CanOpenGameSystems())return;
        var graph=source?.Document;
        var items=ProjectItems.List(project);
        var hud=SceneHud.Elements(scene);
        var actor=scene.Entities.SingleOrDefault(e=>e.Id==ScenePlayer.Read(scene).Id&&e.Enabled);
        bool hasPlayer=actor is not null&&SceneBox2D.Read(actor) is {IsTrigger:false};
        bool Selectable(ForgeSceneEntity e)=>e.Enabled&&!_fixedObjects.Contains(e.Id)&&!_hiddenObjects.Contains(e.Id);
        var targets=scene.Entities.Where(e=>e.Id!=actor?.Id&&Selectable(e)).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id).ToArray();
        string MissingPlayer=L("Сначала создайте игрока с обычным коллайдером.","Create a player with a solid collider first.");
        string MissingItems=L("Сначала добавьте предметы в библиотеку проекта.","Add items to the project library first.");
        string MissingData=L("Ссылки на параметры проекта проверены не полностью; мастер недоступен.","Project data references are incomplete; wizard unavailable.");
        string Ready=L("Можно настроить. Мастер проверит параметры перед применением.","Ready to configure. The wizard validates settings before applying.");
        var repeatedNames=scene.Entities.GroupBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase)
            .Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        string Label(ForgeSceneEntity e)=>repeatedNames.Contains(e.Name)?e.Name+" · "+e.Id.ToString("D"):e.Name;
        GameSystemsWindow.Target Make(Guid? id,string label,string detail,bool available,Guid? node=null,bool openHud=false,bool edit=false,GameSystemsWindow.SystemKind? prerequisite=null,bool locate=false)=>new(id,label,detail,available,node,openHud,ExistingWizard:edit,Prerequisite:prerequisite,LocateOnly:locate);
        GameSystemsWindow.Target[] One(string detail,bool available=true,bool edit=false,GameSystemsWindow.SystemKind? prerequisite=null)=>[Make(null,"",detail,available,edit:edit,prerequisite:prerequisite)];
        // Discover existing authored objects by their actual components, never by a name or guessed role.
        // Keep the new-object command explicit and separate; selecting an existing object cannot open a generator.
        GameSystemsWindow.Target[] ExistingObjectRows(Func<ForgeSceneEntity,bool> predicate,string existingDetail,
            string newLabel,string newDetail,bool canCreate,GameSystemsWindow.SystemKind? prerequisite=null)=>
            targets.Where(predicate).Select(e=>Make(e.Id,Label(e),existingDetail,true,locate:true))
                .Append(Make(null,newLabel,newDetail,canCreate,prerequisite:prerequisite)).ToArray();
        GameSystemsWindow.Target? Existing(ForgeSceneEntity? e,Func<string?,bool> screen)
        {
            var ids=hud.Where(h=>screen(h.Screen)).Select(h=>h.Id).ToHashSet();
            if(ids.Count==0)return null;
            var node=graph?.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id") is Guid id&&ids.Contains(id)) ??
                graph?.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id") is Guid id&&ids.Contains(id));
            return Make(e?.Id,e is null?"":Label(e),node is null?L("Найдены элементы HUD; соответствующий узел не обнаружен. Проверьте интерфейс.",
                "HUD elements found; no matching graph node. Inspect the interface."):
                L("Найдены элементы HUD и точная ссылка в графе. Откройте логику для редактирования.",
                    "HUD elements and exact graph reference found. Open logic to edit."),true,node?.Id,node is null);
        }
        // A cheap, conservative availability check. The real wizard performs full scene and graph validation.
        var reservedZones=graph?.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).ToHashSet()??[];
        bool ZoneAvailable(ForgeSceneEntity e)
        {
            if(e.PrefabInstance is not null||reservedZones.Contains(e.Id)||actor is null||SceneBox2D.Read(actor) is not {} body)return false;
            if(SceneTriggerZone2D.Read(e) is {} zone)return body.CanCollide(zone.SensorShape());
            if(SceneBox2D.Read(e) is {IsTrigger:true} box)return QuestTurnInSettings.CanAttach(scene,e,graph)&&body.CanCollide(box);
            return body.CollidesWith!=0;
        }
        GameSystemsWindow.Target[] ObjectRows(bool shop,bool loot)
        {
            if(targets.Length==0)return One(hasPlayer?L("Создайте отдельный объект на сцене.","Create a separate scene object."):MissingPlayer,false,prerequisite:hasPlayer?GameSystemsWindow.SystemKind.Objects:GameSystemsWindow.SystemKind.Player);
            return targets.Select(e=>{
                if(!loot)
                {
                    if(shop&&hud.Any(h=>h.Screen==ShopAuthoring.Screen(e.Id))&&ShopEdit.Recognize(scene,graph,e.Id,items) is {} existingShop)
                        return Make(e.Id,Label(e),L("Изменить цены, количество и требования существующего магазина.","Edit existing shop prices, amounts and requirements."),ShopEdit.SourcesAvailable(existingShop,report,items),edit:true);
                    if(!shop&&hud.Any(h=>h.Screen=="Dialogue "+e.Id.ToString("N"))&&ObjectDialogueEdit.Recognize(scene,graph,e.Id) is not null)
                        return Make(e.Id,Label(e),L("Редактировать реплики, ответы и действия существующего диалога.","Edit existing dialogue lines, replies and effects."),!report.Incomplete,edit:true);
                    if(Existing(e,s=>s==(shop?ShopAuthoring.Screen(e.Id):"Dialogue "+e.Id.ToString("N"))) is {} existing)return existing;
                    if(!hasPlayer)return Make(e.Id,Label(e),MissingPlayer,false,prerequisite:GameSystemsWindow.SystemKind.Player);
                    if(report.Incomplete)return Make(e.Id,Label(e),MissingData,false);
                    if(shop&&items.Length==0)return Make(e.Id,Label(e),MissingItems,false,prerequisite:GameSystemsWindow.SystemKind.Items);
                    if(shop&&report.Rows.Count(r=>CollectibleScriptSettings.IsCounterKey(r.Key))<2)
                        return Make(e.Id,Label(e),L("Добавьте валюту и количество предмета в общие параметры.","Create currency and an item quantity in shared data."),false,prerequisite:GameSystemsWindow.SystemKind.Defaults);
                    bool dialogueShop=shop&&hud.Any(h=>h.Screen=="Dialogue "+e.Id.ToString("N"))&&ShopAuthoring.AvailableDialogueSignals(scene,e.Id,graph,report).Any();
                    bool available=ZoneAvailable(e)||dialogueShop;
                    string hint=dialogueShop?L("Торговля по результату завершённого диалога этого NPC.","Trade after a completed dialogue with this NPC."):
                        available?Ready:L("Зона уже занята, объект несовместим или входит в связанный шаблон.","Interaction zone occupied, object incompatible or linked prefab.");
                    return Make(e.Id,Label(e),hint,available);
                }
                if(LootEdit.Recognize(scene,graph,e.Id,items) is {} existingLoot)
                    return Make(e.Id,Label(e),existingLoot.Plan.AfterDefeat?L("Изменить награду за поражение или разрушение.","Edit defeat or destruction reward."):
                        L("Редактировать количество и шансы существующей добычи.","Edit existing loot amounts and chances."),LootEdit.SourcesAvailable(existingLoot,report,items),edit:true);
                var enter=graph?.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==e.Id);
                if(graph is not null&&LootAuthoring.HasFlagReference(graph,e.Id))
                {
                    var existingEntry=enter??graph.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Timer&&
                        graph.Connections.Any(link=>link.FromNodeId==n.Id&&graph.Nodes.Any(guard=>guard.Id==link.ToNodeId&&
                        SceneGraphDraft.ReadValue(guard,"key")==CollectibleScriptSettings.FlagKey(e.Id))));
                    return Make(e.Id,Label(e),L("Найдена собственная логика однократной награды. Откройте её граф.","Custom one-time reward logic found. Open its graph."),existingEntry is not null,existingEntry?.Id);
                }
                if(!hasPlayer)return Make(e.Id,Label(e),MissingPlayer,false,prerequisite:GameSystemsWindow.SystemKind.Player);
                if(report.Incomplete)return Make(e.Id,Label(e),MissingData,false);
                if(items.Length==0)return Make(e.Id,Label(e),MissingItems,false,prerequisite:GameSystemsWindow.SystemKind.Items);
                if(LootAuthoring.IsDefeatSource(e))
                    return Make(e.Id,Label(e),L("Настроить выдачу предмета после поражения или разрушения, без изменения коллайдера.","Configure item award after defeat or destruction, without changing collision."),true);
                bool ok=CollectibleScriptSettings.SupportsEntity(e,true)&&!SceneTriggerZone2D.Read(e).HasValue&&e.PrefabInstance is null&&enter is null&&
                    (SceneBox2D.Read(e) is not {} trigger||SceneBox2D.Read(actor!)!.Value.CanCollide(trigger));
                return Make(e.Id,Label(e),ok?Ready:L("Нужен спрайт и свободный совместимый коллайдер подбора.","A sprite and unused compatible pickup collider are required."),ok);
            }).ToArray();
        }
        GameSystemsWindow.Target[] PlayerRows(Func<string?,bool> screen,bool needsItems=true)
        {
            var existing=Existing(actor,screen);if(existing is not null)return [existing];
            if(!hasPlayer||actor is null||!Selectable(actor))return One(MissingPlayer,false,prerequisite:GameSystemsWindow.SystemKind.Player);
            bool ok=(!needsItems||items.Length>0)&&!report.Incomplete;
            return [Make(actor.Id,Label(actor),needsItems&&items.Length==0?MissingItems:report.Incomplete?MissingData:Ready,ok,prerequisite:needsItems&&items.Length==0?GameSystemsWindow.SystemKind.Items:null)];
        }
        GameSystemsWindow.Target[] EnvironmentRows(string screen)
        {
            if(screen==WeatherAuthoring.Screen("")&&WeatherEdit.Recognize(scene,graph) is {} weather)
                return One(L("Изменить состояния, декорации и длительность существующей погоды.","Edit existing weather states, scenery and duration."),weather.SourcesAvailable(scene,report),edit:true);
            if(screen==DayCycleAuthoring.Screen&&DayCycleEdit.Recognize(scene,graph) is not null)
                return One(L("Изменить длительность и освещение существующих фаз.","Edit duration and lighting of existing phases."),!report.Incomplete,edit:true);
            var existing=Existing(null,s=>s==screen);
            return existing is not null?[existing]:One(report.Incomplete?MissingData:Ready,!report.Incomplete);
        }
        var rows=new List<GameSystemsWindow.SystemRow>();
        void Add(GameSystemsWindow.SystemKind kind,string group,string title,string summary,GameSystemsWindow.Target[] choices)=>
            rows.Add(new(kind,group,title,summary,choices));
        var setup=L("Основа проекта","Project foundation");var playerGroup=L("Игрок и развитие","Player and progression");
        var world=L("Объекты и мир","Objects and world");var finish=L("Проверка и выпуск","Play and release");
        bool canCreate=CanCreatePrototypeShape();
        Add(GameSystemsWindow.SystemKind.Player,setup,L("Игрок","Player"),L("Создайте контролируемый объект, движение и камеру.","Create a controllable object, movement and camera."),
            hasPlayer&&actor is not null?[Make(actor.Id,Label(actor),L("Игрок уже настроен. Выберите его, чтобы изменить компоненты в инспекторе.","Player is configured. Select it to change components in the inspector."),Selectable(actor),locate:true)]:
            One(CanAuthorGamePlayer(scene)?L("Создайте первого игрока через мастер объектов.","Create the first player with the object wizard."):MissingPlayer,CanAuthorGamePlayer(scene)&&canCreate));
        Add(GameSystemsWindow.SystemKind.Objects,setup,L("Создать объект","Create object"),L("Выберите назначение, готовый или собственный спрайт, размер и координаты.","Choose a role, a built-in or custom sprite, size and position."),One(Ready,canCreate));
        bool canZone=canCreate&&scene.Entities.Count(e=>SceneTriggerZone2D.Read(e).HasValue)<SceneTriggerZone2D.Limit;
        Add(GameSystemsWindow.SystemKind.TriggerZone,world,L("Триггерная зона","Trigger zone"),L("Выберите существующую область или создайте новую без физического препятствия.","Select an existing area or create one without a physical obstacle."),
            ExistingObjectRows(e=>SceneTriggerZone2D.Read(e).HasValue,
                L("Зона уже настроена. Выберите её на сцене для изменения границ, слоёв и событий объекта.","Zone configured. Select it in the scene to change bounds, layers and object events."),
                L("Новая триггерная зона","New trigger zone"),canZone?Ready:L("В этой сцене сейчас нельзя добавить независимую зону.","An independent zone cannot be added to this scene right now."),canZone));
        Add(GameSystemsWindow.SystemKind.Checkpoint,finish,L("Контрольная точка","Checkpoint"),L("Выберите существующую или добавьте зону сохранения и восстановления прогресса.","Select an existing or add a new save and restore zone."),
            ExistingObjectRows(e=>SceneBox2D.Read(e) is {IsTrigger:true,TriggerAction:6},
                L("Контрольная точка уже настроена. Выберите её для изменения размеров и восстановления здоровья через инспектор.","Checkpoint configured. Select it to change size and health restoration in the inspector."),
                L("Новая контрольная точка","New checkpoint"),hasPlayer?Ready:MissingPlayer,canCreate&&CanCreatePrototypeGoal(scene),prerequisite:hasPlayer?null:GameSystemsWindow.SystemKind.Player));
        Add(GameSystemsWindow.SystemKind.LevelMap,finish,L("Карта уровней","Level map"),L("Сцены, стартовый уровень и переходы по точным идентификаторам.","Scenes, start level and transitions by exact identity."),
            One(L("Откроется действительная карта проекта.","Opens the actual project map."),SceneConnectionsButton.IsEnabled));
        Add(GameSystemsWindow.SystemKind.Items,setup,L("Предметы и валюта","Items and currency"),L("Общий каталог для магазина, инвентаря, экипировки и наград.","Shared catalogue for shops, inventory, equipment and rewards."),One(L("Карточек предметов: ","Item cards: ")+items.Length));
        Add(GameSystemsWindow.SystemKind.Defaults,setup,L("Начальные параметры","Initial values"),L("Настройте стартовые деньги, запасы, флаги и счётчики.","Set starting currency, stock, flags and counters."),One(report.Incomplete?MissingData:L("Известных общих ключей: ","Known shared keys: ")+report.Rows.Length));
        // Open the existing inventory form directly; do not make a second copy just to change its values.
        GameSystemsWindow.Target[] InventoryRows()
        {
            if(!hasPlayer||actor is null||!Selectable(actor))
                return One(MissingPlayer,false,prerequisite:GameSystemsWindow.SystemKind.Player);
            var inventoryRows=new List<GameSystemsWindow.Target>();
            if(source is not null)
            {
                foreach(var shape in InventorySlotsAuthoring.Recognize(scene,catalog,source).OrderBy(s=>s.Screen,StringComparer.CurrentCultureIgnoreCase).ThenBy(s=>s.Entry))
                {
                    bool editable=shape.Slots.Any(slot=>slot.Initial.Action!=InventorySlotAction.None);
                    inventoryRows.Add(new(actor.Id,Label(actor)+" · "+shape.Screen+" · "+shape.Entry.ToString("N")[..8],
                        L("Слотов: ","Slots: ")+shape.Slots.Length+" · "+(editable?
                            L("Изменить расход, лечение и эффекты без пересоздания.","Edit cost, healing and effects without rebuilding."):
                            L("Панель отображает предметы; её вид и логику можно изменить в графе.","This panel displays items; edit its appearance and flow in the graph.")),
                        true,Node:editable?null:shape.Entry,ExistingWizard:editable,ActionEntry:editable?shape.Entry:null));
                }
            }
            inventoryRows.Add(Make(actor.Id,Label(actor)+" · "+L("Новый инвентарь","New inventory"),Ready,CanOpenInventorySlots()));
            return inventoryRows.ToArray();
        }
        Add(GameSystemsWindow.SystemKind.Inventory,playerGroup,L("Инвентарь и использование","Inventory and use"),
            L("Настройте существующие слоты и эффекты или создайте отдельную новую панель.","Configure existing slots and effects or create a separate new panel."),InventoryRows());
        Add(GameSystemsWindow.SystemKind.SharedLoadout,playerGroup,L("Наборы из другой сцены","Sets from another scene"),L("Подключить инвентарь и экипировку из другой сцены без создания новых параметров предметов.","Connect inventory and equipment from another scene without creating new item data."),One(!hasPlayer?MissingPlayer:report.Incomplete?MissingData:report.TotalScenes<2?L("Создайте ещё одну сцену.","Create another scene first."):Ready,hasPlayer&&!report.Incomplete&&report.TotalScenes>1,prerequisite:!hasPlayer?GameSystemsWindow.SystemKind.Player:report.TotalScenes<2?GameSystemsWindow.SystemKind.LevelMap:null));
        var existingGear=hasPlayer&&actor is not null&&Selectable(actor)?GearEdit.Recognize(scene,graph,items):null;
        bool gearEditable=false;
        if(existingGear is not null&&source is not null)
        {
            try{gearEditable=await SharedLoadoutCatalog.CanEditGearAsync(project,scene,source,catalog,report,items,existingGear);}
            catch(Exception loadoutError)when(loadoutError is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or GraphDiagnosticException){gearEditable=false;}
            if(!Current()||!CanOpenGameSystems())return;
        }
        Add(GameSystemsWindow.SystemKind.Gear,playerGroup,L("Экипировка","Equipment"),L("Выбор и снятие предмета с реальным игровым эффектом.","Equip and remove items with an actual gameplay effect."),existingGear is not null&&actor is not null
                ?[Make(actor.Id,Label(actor),L("Изменить эффекты скорости экипировки для текущей сцены.","Edit equipment speed effects for the current scene."),gearEditable,edit:true)]
                :PlayerRows(s=>s==GearAuthoring.Screen));
        var actionTargets=PlayerObjectActionSettings.EligibleTargets(scene);
        bool hasActionInput=QuestTurnInSettings.AvailableKeys(scene,graph).Length>0||PlayerObjectActionSettings.AvailableButtons(scene,graph).Length>0;
        Add(GameSystemsWindow.SystemKind.PlayerObjectAction,playerGroup,L("Действие по объектам","Action on objects"),
            L("Настройте ввод игрока, воздействие на здоровье или прочность и необязательный расход предмета.","Configure player input, health or durability effects and optional item cost."),
            One(!hasPlayer?MissingPlayer:actionTargets.Length==0?L("Сначала настройте здоровье NPC или прочность объекта.","Set up NPC health or object durability first."):
                !hasActionInput?L("Нет свободной клавиши или кнопки HUD.","No free key or HUD button."):
                L("Подходящих объектов: ","Eligible objects: ")+actionTargets.Length,hasPlayer&&actionTargets.Length>0&&hasActionInput,prerequisite:!hasPlayer?GameSystemsWindow.SystemKind.Player:actionTargets.Length==0?GameSystemsWindow.SystemKind.NpcHealth:!hasActionInput?GameSystemsWindow.SystemKind.Hud:null));
        var existingActions=PlayerObjectActionEdit.Recognize(scene,graph,items);
        Add(GameSystemsWindow.SystemKind.PlayerObjectActionEdit,playerGroup,L("Готовые действия игрока","Existing player actions"),
            L("Настройте радиус, очки воздействия и расход, не пересоздавая связи.","Edit radius, effect points and cost without replacing bindings."),
            existingActions.Length==0?One(L("Сначала создайте действие по объектам.","Create an action on objects first."),false,prerequisite:GameSystemsWindow.SystemKind.PlayerObjectAction):
            existingActions.Select(a=>new GameSystemsWindow.Target(a.Settings.Player,
                string.Join(" + ",new[]{a.Settings.Key,a.Settings.Button is Guid id?SceneHud.Read(scene).Buttons.Single(b=>b.Id==id).Text:null}.OfType<string>())+" · "+a.Entry.ToString("N")[..8],
                L("Цели: ","Targets: ")+string.Join(", ",a.Settings.Targets.Select(id=>Label(scene.Entities.Single(e=>e.Id==id))))+
                L(" · Радиус: "," · Radius: ")+a.Settings.Radius+L(" · Очки: "," · Points: ")+a.Settings.Damage+
                (a.Settings.CostItem is {} item?L(" · Расход: "," · Cost: ")+item.Name+" × "+a.Settings.Cost:""),true,ExistingWizard:true,ActionEntry:a.Entry)).ToArray());
        var progressionRows=actor is not null&&ProgressionEdit.Recognize(scene,graph) is {} progressionEdit
            ?new[]{Make(actor.Id,Label(actor),L("Изменить опыт за уровень, цены, пределы и существующие требования.","Edit XP threshold, costs, caps and existing requirements."),Selectable(actor)&&ProgressionEdit.SourcesAvailable(progressionEdit,report),edit:true)}
            :PlayerRows(s=>s==ProgressionAuthoring.Screen,false);
        Add(GameSystemsWindow.SystemKind.Progression,playerGroup,L("Развитие игрока","Player progression"),L("Опыт, уровни, очки и до шести настраиваемых характеристик.","XP, levels, points and up to six configurable attributes."),progressionRows);
        Add(GameSystemsWindow.SystemKind.Quest,playerGroup,L("Новое задание","New quest"),L("Последовательные цели, награды, индикатор прогресса.","Ordered objectives, rewards, progress indicator."),
            hasPlayer&&actor is not null&&Selectable(actor)?[Make(actor.Id,Label(actor),report.Incomplete?MissingData:Ready,!report.Incomplete)]:One(MissingPlayer,false,prerequisite:GameSystemsWindow.SystemKind.Player));
        var quests=ProjectQuestEdit.Screens(scene).Select(screen=>{
            var shape=ProjectQuestEdit.Recognize(scene,graph,screen,items);
            if(shape is not null&&actor is not null&&Selectable(actor))
                return new GameSystemsWindow.Target(actor.Id,shape.Title.Length>0?shape.Title:shape.State,
                    L("Изменить цели, пороги и награды без сброса прогресса.","Edit objectives, thresholds and rewards without resetting progress."),true,QuestScreen:screen,ExistingWizard:true);
            return Existing(actor,s=>s==screen) is {} prior?prior with{Label=screen[6..]}:Make(actor?.Id,screen[6..],L("Откройте граф задания.","Open the quest graph."),false);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.QuestEdit,playerGroup,L("Готовые задания","Existing quests"),L("Выберите конкретное задание для настройки.","Select a specific quest to edit."),
            quests.Length>0?quests:One(L("Сначала создайте задание.","Create a quest first."),false,prerequisite:GameSystemsWindow.SystemKind.Quest));
        bool journalExists=SceneHud.Elements(scene).Any(e=>e.Screen==QuestJournalAuthoring.Screen);
        Add(GameSystemsWindow.SystemKind.QuestJournal,playerGroup,L("Журнал заданий","Quest journal"),L("Модальная панель реальных заданий и прогресса из любых сцен проекта.","Modal panel for actual quests and progress across project scenes."),
            journalExists?[new GameSystemsWindow.Target(null,L("Журнал уже создан","Journal already created"),L("Настроить состав журнала без сброса прогресса.","Edit journal selection without resetting progress."),!report.Incomplete,ExistingWizard:true)]:
            One(L("Выберите задания проекта и кнопку открытия.","Choose project quests and the open button."),!report.Incomplete));
        Add(GameSystemsWindow.SystemKind.Npc,world,L("Персонаж NPC","NPC character"),L("Выберите существующего персонажа или создайте нового со спрайтом, патрулём и приближением.","Select an existing character or create one with a sprite, patrol and approach."),
            ExistingObjectRows(e=>SceneDecorBehaviour.Read(e) is {Mode:"encounter"},
                L("NPC уже настроен. Выберите его на сцене для изменения движения, внешности и компонентов.","NPC configured. Select it in the scene to change movement, appearance and components."),
                L("Новый NPC","New NPC"),CanCreatePrototypeGoal(scene)?Ready:MissingPlayer,CanCreatePrototypeGoal(scene)&&canCreate,prerequisite:hasPlayer?null:GameSystemsWindow.SystemKind.Player));
        var contactTargets=targets.Where(e=>SceneDecorBehaviour.Read(e) is {Mode:"encounter"}).Select(e=>{
            if(EncounterContactEdit.Recognize(scene,graph,e) is not null)
                return Make(e.Id,Label(e),L("Изменить расстояние, интервал и величину контакта.","Edit contact distance, interval and amount."),true,edit:true);
            var existing=EncounterContactSettings.Existing(graph).FirstOrDefault(c=>c.Npc==e.Id);
            if(existing.Entry!=Guid.Empty)return Make(e.Id,Label(e),L("Открыть настроенное событие контакта.","Open the configured contact event."),true,existing.Entry);
            var reason=EncounterContactSettings.Reason(scene,e,graph);
            return Make(e.Id,Label(e),reason??Ready,reason is null);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.NpcContact,world,L("Игровой контакт NPC","NPC gameplay contact"),L("Настройте расстояние, интервал и уменьшение здоровья игрока при близости.","Configure proximity, interval and player health reduction."),
            contactTargets.Length>0?contactTargets:One(L("Сначала создайте персонажа NPC.","Create an NPC character first."),false,prerequisite:GameSystemsWindow.SystemKind.Npc));
        var relationTargets=targets.Where(e=>SceneDecorBehaviour.Read(e) is {Mode:"encounter"}).Select(e=>{
            if(NpcRelationshipEdit.Recognize(scene,graph,e) is {} relationEdit&&NpcRelationshipEdit.SourcesAvailable(relationEdit,report))
                return Make(e.Id,Label(e),L("Изменить порог и условие существующего отношения.","Edit the existing relationship threshold and comparison."),true,edit:true);
            if(NpcRelationshipSettings.Existing(graph,e) is Guid entry)
                return Make(e.Id,Label(e),L("Открыть правило отношения к игроку.","Open player relationship rule."),true,entry);
            var reason=NpcRelationshipSettings.Reason(scene,e,graph,report);
            return Make(e.Id,Label(e),reason??Ready,reason is null);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.NpcRelationship,world,L("Отношения NPC","NPC relationships"),
            L("Свяжите режим поведения с репутацией или фракцией проекта.","Link behaviour to project reputation or faction."),
            relationTargets.Length>0?relationTargets:One(L("Сначала создайте персонажа NPC.","Create an NPC character first."),false,prerequisite:GameSystemsWindow.SystemKind.Npc));
        var healthTargets=targets.Where(e=>SceneDecorBehaviour.Read(e) is {Mode:"encounter"}).Select(e=>{
            var reason=NpcHealthAuthoring.Reason(scene,e,graph);var health=SceneNpcHealth2D.Read(e);
            return Make(e.Id,Label(e),reason??(health is {} h?L("Здоровье: ","Health: ")+h.MaxHealth:Ready),reason is null,edit:health.HasValue);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.NpcHealth,world,L("Здоровье NPC","NPC health"),
            L("Максимум здоровья, поражение, остановка поведения и событие для награды.","Maximum health, defeat, behaviour stop and reward event."),
            healthTargets.Length>0?healthTargets:One(L("Сначала создайте персонажа NPC.","Create an NPC character first."),false,prerequisite:GameSystemsWindow.SystemKind.Npc));
        Add(GameSystemsWindow.SystemKind.DialogueLibrary,world,L("Диалоги проекта","Project dialogues"),L("Создавайте и сохраняйте реплики и ветвления отдельно от сцены, затем назначайте персонажам.","Create and save dialogue branches independently of scenes, then assign to characters."),
            One(L("Не требуется выбирать персонажа, создавать игрока или сохранять сцену.","No character selection, player, or scene save required.")));
        Add(GameSystemsWindow.SystemKind.Dialogue,world,L("Диалог","Dialogue"),L("Реплики, варианты ответов и действия от выбранного персонажа.","Dialogue lines, choices and actions from a chosen character."),ObjectRows(false,false));
        Add(GameSystemsWindow.SystemKind.Shop,world,L("Торговец","Merchant"),L("Товары из каталога, цены, запас и кошелёк.","Catalogue offers, prices, stock and wallet."),ObjectRows(true,false));
        Add(GameSystemsWindow.SystemKind.Loot,world,L("Добыча","Loot"),L("Вес, количество, вместимость, однократный подбор или награда за поражение.","Weighted chance, quantity, capacity, pickup or defeat reward."),ObjectRows(false,true));
        var worldEdits=GuidedWorldEditCatalog.Read(scene,catalog,source);
        GuidedWorldEditRoute? WorldRoute(string preset,Guid id)=>GuidedWorldEditCatalog.Kind(preset) is {} kind?
            worldEdits.SingleOrDefault(r=>r.Kind==kind&&r.Owner==id):null;
        GameSystemsWindow.Target WorldTarget(ForgeSceneEntity e,GuidedWorldEditRoute route)=>new(e.Id,Label(e),
            L("Редактировать существующую настройку и проверить действие. UUID и связи сохраняются.",
                "Edit the existing settings and rehearse the action. IDs and links are preserved."),
            true,ExistingWizard:true,WorldEdit:route);
        var storagePreset=MechanicPreset.All.Single(p=>p.Id=="StorageTransfer");
        var storageTargets=targets.Where(e=>WorldRoute("StorageTransfer",e.Id) is not null||ZoneAvailable(e)&&storagePreset.Unavailable(scene,e,false,false) is null).Select(e=>{
            if(WorldRoute("StorageTransfer",e.Id) is {} route)return WorldTarget(e,route);
            return Make(e.Id,Label(e),L("Внести или забрать предмет у зоны с сохранением общего количества.","Deposit or withdraw items at this zone, using saved shared stock."),hasPlayer);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.Storage,world,L("Хранилище","Storage"),L("Предмет из библиотеки, отдельный запас, вместимость и ввод.","Catalogue item, separate stock, capacity and input."),
            storageTargets.Length>0?storageTargets:One(L("Сначала создайте свободную пассивную зону.","Create an unused passive zone first."),false,prerequisite:hasPlayer?GameSystemsWindow.SystemKind.TriggerZone:GameSystemsWindow.SystemKind.Player));
        var workshops=targets.Select(e=>{
            if(hud.Any(h=>h.Screen==CraftStationAuthoring.Screen(e.Id))&&CraftStationEdit.Recognize(scene,graph,e.Id,items) is {} workshop)
                return Make(e.Id,Label(e),L("Изменить количества, требования и расход существующей мастерской.","Edit existing workshop quantities, requirements and material costs."),
                    CraftStationEdit.SourcesAvailable(workshop,report,items),edit:true);
            if(Existing(e,s=>s==CraftStationAuthoring.Screen(e.Id)) is {} existing)return existing;
            bool available=hasPlayer&&!report.Incomplete&&items.Length>=2&&ZoneAvailable(e);
            return Make(e.Id,Label(e),!hasPlayer?MissingPlayer:report.Incomplete?MissingData:items.Length<2?
                L("Добавьте хотя бы два предмета в библиотеку.","Create at least two catalogue items."):available?
                L("Настроить до четырёх рецептов, материалы, требования и готовый интерфейс.","Set up to four recipes, materials, requirements and a ready HUD."):
                L("Нужна свободная зона взаимодействия.","Requires an unused interaction zone."),available,prerequisite:!hasPlayer?GameSystemsWindow.SystemKind.Player:items.Length<2?GameSystemsWindow.SystemKind.Items:!available&&!report.Incomplete?GameSystemsWindow.SystemKind.TriggerZone:null);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.CraftStation,world,L("Мастерская","Workshop"),
            L("Общее окно крафта: 1–4 рецепта, 1–3 материала, вместимость и условия.","Shared crafting panel: 1–4 recipes, 1–3 materials, capacity and requirements."),
            workshops.Length>0?workshops:One(L("Создайте объект мастерской.","Create a workshop object."),false,prerequisite:hasPlayer?GameSystemsWindow.SystemKind.Objects:GameSystemsWindow.SystemKind.Player));
        // The mature guided trigger recipes are exposed by intent, not duplicated in a second runtime.
        var guidedKinds=new Dictionary<GameSystemsWindow.SystemKind,string>{
            [GameSystemsWindow.SystemKind.SharedSwitch]="SharedSwitch",[GameSystemsWindow.SystemKind.ProgressZone]="ProgressZone",
            [GameSystemsWindow.SystemKind.TimedActivation]="TimedActivation",[GameSystemsWindow.SystemKind.LockedPortal]="LockedPortal",
            [GameSystemsWindow.SystemKind.ChoicePortal]="ChoicePortal",[GameSystemsWindow.SystemKind.CompositeGate]="CompositeGate",
            [GameSystemsWindow.SystemKind.RepeatableExchange]="RepeatableExchange"};
        int otherLevels=catalog.Count(level=>level.SceneId!=scene.SceneId);
        foreach(var (kind,presetId) in guidedKinds)
        {
            var preset=MechanicPreset.All.Single(p=>p.Id==presetId);int requiredLevels=kind==GameSystemsWindow.SystemKind.ChoicePortal?2:kind==GameSystemsWindow.SystemKind.LockedPortal?1:0;
            var choices=targets.Select(e=>{
                if(WorldRoute(presetId,e.Id) is {} existing)return WorldTarget(e,existing);
                GameSystemsWindow.SystemKind? prerequisite=null;
                string? reason=null;
                if(!hasPlayer){reason=MissingPlayer;prerequisite=GameSystemsWindow.SystemKind.Player;}
                else if(report.Incomplete)reason=MissingData;
                else if(otherLevels<requiredLevels){reason=L("Создайте нужные сцены назначения: ","Create the required destination scenes: ")+requiredLevels;prerequisite=GameSystemsWindow.SystemKind.LevelMap;}
                else if(reservedZones.Contains(e.Id))reason=L("Зона уже связана с логикой. Выберите другую зону или откройте текущий граф.","Zone already has logic. Choose another zone or open its current graph.");
                else if(!ObjectiveGateSettings.SupportsEntity(e,allowMissingCollider:true)||!ZoneAvailable(e))
                {reason=L("Нужна свободная совместимая зона; физический коллайдер не заменяется.","An unused compatible zone is required; solid colliders are not replaced.");prerequisite=GameSystemsWindow.SystemKind.TriggerZone;}
                else if(preset.Unavailable(scene,e,false,false,portalAvailable:otherLevels>=requiredLevels) is string blocked)reason=EditorLocalization.Get(blocked);
                return Make(e.Id,Label(e),reason??Ready,reason is null,prerequisite:prerequisite);
            }).ToArray();
            Add(kind,world,preset.Title,EditorLocalization.Get(preset.DescriptionKey),choices.Length>0?choices:
                One(hasPlayer?L("Создайте свободный объект или зону.","Create an unused object or zone."):MissingPlayer,false,
                    prerequisite:hasPlayer?GameSystemsWindow.SystemKind.TriggerZone:GameSystemsWindow.SystemKind.Player));
        }
        var signalInputs=SceneSignalAuthoring.AvailableInputs(scene,graph);
        var signalReceivers=SceneSignalAuthoring.Receivers(graph);
        bool signalEditable=signalReceivers.Any(e=>SceneSignalAuthoring.Recognize(scene,graph,e.EntryNodeId) is not null);
        var signalRows=new List<GameSystemsWindow.Target>{Make(null,L("Все источники и получатели","All inputs and receivers"),
            L("Свободных источников: ","Free inputs: ")+signalInputs.Length+L(" · получателей: "," · receivers: ")+signalReceivers.Length,
            signalInputs.Length>0||signalEditable,edit:signalEditable)};
        // Expose an exact zone direction, never substitute another input or replace a connected event.
        foreach(var entity in targets)
        {
            foreach(var kind in new[]{SceneSignalInputKind.ZoneEnter,SceneSignalInputKind.ZoneExit})
            {
                var input=new SceneSignalInput(kind,null,entity.Id);
                string caption=Label(entity)+" · "+(kind==SceneSignalInputKind.ZoneEnter?L("Вход","Enter"):L("Выход","Exit"));
                if(signalInputs.Any(c=>c.Input==input))
                    signalRows.Add(new(entity.Id,caption,L("Подключить это событие к выбранному или новому сигналу.","Connect this exact event to an existing or new signal."),true,SignalInput:input));
                else
                {
                    var existing=(graph?.Nodes??[]).Where(n=>n.NodeTypeId==(kind==SceneSignalInputKind.ZoneEnter?GraphNodeTypes.TriggerEnter:GraphNodeTypes.TriggerExit)&&
                        SceneGraphDraft.ReadId(n,"entity_id")==entity.Id).Take(2).ToArray();
                    if(existing.Length==1)signalRows.Add(Make(entity.Id,caption,L("Событие уже связано. Откройте его реальный узел.","This event is already linked. Open its actual node."),true,node:existing[0].Id));
                }
            }
        }
        Add(GameSystemsWindow.SystemKind.SceneSignals,world,L("Сигналы сцены","Scene signals"),
            L("Соединить клавишу, кнопку HUD или точный вход/выход выбранной зоны с именованным действием.","Connect a key, HUD button, or exact enter/exit of a selected zone to a named action."),signalRows.ToArray());
        var breakableTargets=targets.Where(e=>SceneBreakable2D.Read(e).HasValue||SceneBox2D.Read(e) is {IsTrigger:false,Dynamic:false,Moving:false,OneWay:false}).Select(e=>{
            string? reason=SceneBreakable2D.UnavailableReason(scene,e);
            if(SceneBreakable2D.HasGraphJointReference(graph,e.Id))reason=L("Объект связан с физическим соединением.","Object is a graph joint endpoint.");
            var existing=SceneBreakable2D.Read(e);
            return Make(e.Id,Label(e),reason??(existing is {} value?L("Прочность: ","Durability: ")+value.Durability:Ready),reason is null||existing.HasValue,edit:existing.HasValue);
        }).ToArray();
        Add(GameSystemsWindow.SystemKind.Breakable,world,L("Разрушаемые объекты","Breakable objects"),
            L("Прочность, накопленный урон, отключение реальной коллизии и сохранение состояния.","Durability, damage, removal of actual collision and saved destruction state."),
            breakableTargets.Length>0?breakableTargets:One(L("Создайте спрайт с неподвижным сплошным коллайдером.","Create a sprite with a stationary solid collider."),false,prerequisite:GameSystemsWindow.SystemKind.Objects));
        Add(GameSystemsWindow.SystemKind.Day,world,L("Время суток","Day cycle"),L("Четыре фазы, фон и интенсивность фонарей.","Four phases, ambient lighting and light intensity."),EnvironmentRows(DayCycleAuthoring.Screen));
        Add(GameSystemsWindow.SystemKind.Weather,world,L("Погода и декорации","Weather and decorations"),L("Переключайте видимые наборы декораций и эффекты частиц.","Switch visible decoration and particle-effect groups."),EnvironmentRows(WeatherAuthoring.Screen("")));
        Add(GameSystemsWindow.SystemKind.Hud,finish,L("Интерфейс игры","Game interface"),L("Редактируйте видимые панели, кнопки и индикаторы.","Edit visible panels, buttons and indicators."),One(L("Элементов HUD: ","HUD elements: ")+hud.Length));
        Add(GameSystemsWindow.SystemKind.Graph,finish,L("Визуальная логика","Visual logic"),L("Просматривайте и изменяйте события и функции.","Inspect and edit events and functions."),One(L("Узлов графа: ","Graph nodes: ")+(graph?.Nodes.Length??0)));
        var controls=SceneControlMap.Build(scene,source);
        Add(GameSystemsWindow.SystemKind.Controls,finish,L("Управление и карта ввода","Controls and input map"),
            L("Посмотрите реальные клавиши и кнопки, найдите пересечения и перейдите к связанному событию.","Review actual keys and buttons, find conflicts, and navigate to their event."),
            One(L("Вводов и кнопок: ","Inputs and buttons: ")+controls.Rows.Length+L(" · предупреждений: "," · warnings: ")+controls.Rows.Count(r=>r.Warnings.Length>0),!_controlMapBusy));
        var briefing=SceneGameBriefing.Read(scene);var ending=SceneGameEnding.Read(scene);
        Add(GameSystemsWindow.SystemKind.Briefing,finish,L("Вступление и цель игры","Introduction and objective"),
            L("Настройте цель и подсказки игроку при запуске.","Set the objective and instructions shown on startup."),
            One(briefing.HasContent?L("Вступление настроено.","Introduction configured."):L("Необязательно: без текста игра запускается сразу.","Optional: without text the game starts directly."),edit:briefing.HasContent));
        bool editedEnding=ending.Win.Length>0||ending.Lose.Length>0;
        Add(GameSystemsWindow.SystemKind.Ending,finish,L("Победа и поражение","Victory and defeat"),
            L("Задайте собственные финальные сообщения, не меняя условий победы или поражения.","Set custom final messages without changing win or lose conditions."),
            One(editedEnding?L("Собственные сообщения настроены.","Custom messages configured."):L("Используются стандартные сообщения.","Default messages are used."),edit:editedEnding));
        // The dashboard reuses the ordinary F5 and project-start commands; neither switches or saves the editor.
        var launchRows=new List<GameSystemsWindow.Target>{Make(null,L("Текущая сцена","Current scene")+" · "+scene.Name,
            project.DefaultScene==scene.SceneId?L("Это начальная сцена игры. Запуск использует текущий черновик.","This is the game's startup scene. Play uses the current draft."):
                L("Проверить текущий черновик сцены.","Preview the current scene draft."),RunPreviewButton.IsEnabled)};
        if(project.DefaultScene is Guid startupId&&startupId!=scene.SceneId&&catalog.SingleOrDefault(level=>level.SceneId==startupId) is {} startup)
            launchRows.Add(new GameSystemsWindow.Target(null,L("С начала игры","From game start")+" · "+startup.Name,
                L("Запустить с начального уровня проекта; текущая несохранённая сцена останется в редакторе и будет доступна при переходе.",
                    "Play from the project startup level; the current unsaved scene stays in the editor and is used on transition."),RunPreviewButton.IsEnabled,RunFromStartup:true));
        Add(GameSystemsWindow.SystemKind.Run,finish,L("Запуск игры","Play game"),L("Проверьте текущую сцену или весь путь с начала игры.","Preview the current scene or the whole path from game start."),launchRows.ToArray());
        Add(GameSystemsWindow.SystemKind.Export,finish,L("Экспорт игры","Export game"),L("Проверьте ресурсы и создайте отдельный Game.exe.","Validate assets and create a standalone Game.exe."),One(L("Откроется действительная предэкспортная проверка.","Opens the actual export readiness check.")));
        var overview=L("Сцена: ","Scene: ")+scene.Name+"   ·   "+L("Игрок: ","Player: ")+(hasPlayer?actor!.Name:L("нет","none"))+
            "   ·   "+L("Предметов: ","Items: ")+items.Length+"   ·   "+L("Узлов: ","Nodes: ")+(graph?.Nodes.Length??0);
        var hudQuota=SceneHud.Read(scene);
        overview+="\n"+L("Интерфейс сцены: кнопки ","Scene UI: buttons ")+hudQuota.Buttons.Length+"/"+HudLayout.MaxButtons+
            L(" · текст "," · text ")+hudQuota.Texts.Length+"/"+HudLayout.MaxTexts+
            L(" · изображения "," · images ")+hudQuota.Images.Length+"/"+HudLayout.MaxImages+
            L(" · шкалы "," · meters ")+hudQuota.Meters.Length+"/"+HudLayout.MaxMeters+
            L(" · события "," · events ")+(graph?.Events.Length??0)+"/"+GraphCompiler.MaxEvents;
        var result=await new GameSystemsWindow(scene.Name,overview,rows.ToArray(),_selectedEntityId,objectScope.HasValue).ShowDialog<GameSystemsWindow.Choice?>(this);
        if(result is null||!Current()||!CanOpenGameSystems())return;
        if(result.Locate)
        {
            if(result.Target.Entity is Guid location&&scene.Entities.Any(e=>e.Id==location&&Selectable(e)))
            {
                RefreshHierarchy(location);FocusSelection();
            }
            return;
        }
        if(result.Target.WorldEdit is {} route&&source is not null)
        {
            await ShowSceneGraphAsync(initialNode:route.Entry,expectedDigest:source.Digest,initialWorldEdit:route);return;
        }
        if(result.Target.Node is Guid node&&source is not null)
        {
            await ShowSceneGraphAsync(initialNode:node,expectedDigest:source.Digest);return;
        }
        if(result.Target.OpenHud){OnSceneHudClick(this,new RoutedEventArgs());return;}
        var e=result.Target.Entity is Guid id?scene.Entities.SingleOrDefault(x=>x.Id==id&&Selectable(x)):null;
        if(result.Target.Entity.HasValue&&e is null)return;
        if(e is not null)RefreshHierarchy(e.Id);
        if(e is not null&&guidedKinds.TryGetValue(result.Kind,out var guidedId))
        {
            var preset=MechanicPreset.All.Single(p=>p.Id==guidedId);
            try{await ConfigureMechanicScriptAsync(project,scene,e,preset,()=>Current()&&_selectedEntityId==e.Id&&!_fixedObjects.Contains(e.Id)&&
                !_hiddenObjects.Contains(e.Id)&&SelectedIds().Count()==1&&!_dragEntityId.HasValue&&!_switching&&!_saving&&!_confirming);}
            catch(Exception error){ReportError(preset.Title,error);}return;
        }
        var click=new RoutedEventArgs();
        switch(result.Kind)
        {
            case GameSystemsWindow.SystemKind.Player: await ShowGameObjectWizardAsync(project,scene,GameObjectRole.Player);break;
            case GameSystemsWindow.SystemKind.Objects: await ShowGameObjectWizardAsync(project,scene,GameObjectRole.Decoration);break;
            case GameSystemsWindow.SystemKind.TriggerZone: await ShowGameObjectWizardAsync(project,scene,GameObjectRole.IndependentZone);break;
            case GameSystemsWindow.SystemKind.Checkpoint: await ShowGameObjectWizardAsync(project,scene,GameObjectRole.Checkpoint);break;
            case GameSystemsWindow.SystemKind.LevelMap: OnSceneConnectionsClick(this,click);break;
            case GameSystemsWindow.SystemKind.Items: OnProjectItemsClick(this,click);break;
            case GameSystemsWindow.SystemKind.Defaults: OnSessionDefaultsClick(this,click);break;
            case GameSystemsWindow.SystemKind.PlayerObjectAction: await OpenPlayerObjectActionAsync();break;
            case GameSystemsWindow.SystemKind.PlayerObjectActionEdit when result.Target.ActionEntry is Guid entry: await OpenPlayerObjectActionEditAsync(entry);break;
            case GameSystemsWindow.SystemKind.Inventory when result.Target.ActionEntry is Guid inventoryEntry&&source is not null:
                await OpenExistingInventorySlotsAsync(inventoryEntry,source.Digest);break;
            case GameSystemsWindow.SystemKind.Inventory: OnInventorySlotsClick(this,click);break;
            case GameSystemsWindow.SystemKind.SharedLoadout: await OpenSharedLoadoutAsync();break;
            case GameSystemsWindow.SystemKind.SceneSignals: await OpenSceneSignalsAsync(result.Target.SignalInput);break;
            case GameSystemsWindow.SystemKind.CraftStation when e is not null: await OpenCraftStationAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.Storage when e is not null:
                try{await ConfigureMechanicScriptAsync(project,scene,e,storagePreset,()=>Current()&&_selectedEntityId==e.Id&&!_fixedObjects.Contains(e.Id)&&
                    SelectedIds().Count()==1&&!_dragEntityId.HasValue&&!_switching&&!_saving&&!_confirming);}
                catch(Exception error){ReportError(L("Хранилище","Storage"),error);}break;
            case GameSystemsWindow.SystemKind.Npc: await ShowGameObjectWizardAsync(project,scene,GameObjectRole.Npc);break;
            case GameSystemsWindow.SystemKind.NpcContact when e is not null: await OpenEncounterContactAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.NpcRelationship when e is not null: await OpenNpcRelationshipAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.NpcHealth when e is not null: await OpenNpcHealthAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.DialogueLibrary: OnProjectDialogueClick(this,click);break;
            case GameSystemsWindow.SystemKind.Dialogue when e is not null: await OpenObjectDialogueAsync(scene,e,true);break;
            case GameSystemsWindow.SystemKind.Shop when e is not null: await OpenObjectShopAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.Loot when e is not null: await OpenObjectLootAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.Breakable when e is not null: await OpenObjectBreakableAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.Gear when e is not null: await OpenPlayerGearAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.Progression when e is not null: await OpenPlayerProgressionAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.QuestEdit when e is not null&&result.Target.QuestScreen is string questScreen: await OpenProjectQuestEditAsync(scene,e,questScreen);break;
            case GameSystemsWindow.SystemKind.QuestJournal: await OpenQuestJournalAsync();break;
            case GameSystemsWindow.SystemKind.Quest when e is not null: await OpenProjectQuestAsync(scene,e);break;
            case GameSystemsWindow.SystemKind.Day: OnDayCycleClick(this,click);break;
            case GameSystemsWindow.SystemKind.Weather: OnWeatherClick(this,click);break;
            case GameSystemsWindow.SystemKind.Hud: OnSceneHudClick(this,click);break;
            case GameSystemsWindow.SystemKind.Graph: OnSceneGraphClick(this,click);break;
            case GameSystemsWindow.SystemKind.Controls: OnSceneControlMapClick(this,click);break;
            case GameSystemsWindow.SystemKind.Briefing: OnGameBriefingClick(this,click);break;
            case GameSystemsWindow.SystemKind.Ending: OnGameEndingClick(this,click);break;
            case GameSystemsWindow.SystemKind.Run: StartCurrentPreview(null,fromStartup:result.Target.RunFromStartup);break;
            case GameSystemsWindow.SystemKind.Export: OnExportGame(this,click);break;
        }
    }
}
