# Создаёт отдельный пример из исходных спрайтов, сохраняя исходный проект.
$ErrorActionPreference = 'Stop'
$examples = 'out/physics-examples'
$demo = Join-Path $examples 'Box2D'
New-Item -ItemType Directory -Force "$demo/Scenes", "$demo/Prefabs" | Out-Null
Copy-Item "samples/2D-Demo/Assets" $demo -Recurse -Force
$project = Get-Content "samples/2D-Demo/Project.forgeproj" -Raw | ConvertFrom-Json
$scene = Get-Content "samples/2D-Demo/Scenes/Main.forgeScene" -Raw | ConvertFrom-Json
$project.project_id = 'ffd74915-b603-4d60-8adf-a09d890802c2'
$project.name = 'Box2D — свободное падение'
$project.default_scene = '23d2648f-6385-4c45-ade3-6dd83dd6f60e'
$scene.scene_id = $project.default_scene
$scene.name = 'Гравитация'
$scene.settings = @{'forge.player.entity'=$scene.entities[3].id; 'forge.player.speed'=180}
# Маяк служит опорой. Два кристалла образуют стопку, робот падает рядом.
$positions = @(@(0,120), @(-50,-40), @(-50,-145), @(55,-100))
if ($scene.entities.Count -ne 4) { throw 'Изменился исходный пример' }
for ($i = 0; $i -lt 4; $i++) {
    $entity = $scene.entities[$i]
    $pose = ($entity.components | Where-Object type_id -eq 'forge.transform2d').data
    $box = $entity.components | Where-Object type_id -eq 'forge.collider2d.box'
    $pose.position_x = $positions[$i][0]
    $pose.position_y = $positions[$i][1]
    $pose.rotation_degrees = 0
    $pose.scale_x = 1
    $pose.scale_y = 1
    if ($i -eq 0) {
        $entity.name = 'Движущаяся платформа'
        $box.schema_version = 9
        $box.data = @{width=40; height=44; offset_x=0; offset_y=0; layer=1; collides_with=255; travel_x=45; travel_y=0; travel_seconds=3}
        $pose.scale_x = 7
        $pose.scale_y = 0.6
    } else {
        $box.schema_version = 5
        $box.data = @{width=40; height=44; offset_x=0; offset_y=0; layer=1; collides_with=255}
        if ($i -eq 3) {
            $box.schema_version = 8
            $box.data += @{density=1; friction=0.4; bounce=0; gravity=1; fixed_rotation=$true; platformer=$true; jump_speed=6}
        }
    }
}
$project | ConvertTo-Json -Depth 20 | Set-Content "$demo/Project.forgeproj" -Encoding utf8NoBOM
$scene | ConvertTo-Json -Depth 20 | Set-Content "$demo/Scenes/Main.forgeScene" -Encoding utf8NoBOM
