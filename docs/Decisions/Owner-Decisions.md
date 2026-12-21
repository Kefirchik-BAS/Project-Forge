# Owner Decisions Register

**Статус:** Open items for product owner  
**Назначение:** собрать только те решения, которые нельзя корректно принять как внутреннюю техническую деталь.

Технические решения, не меняющие пользовательские обещания и коммерческие права, команда может принимать самостоятельно. Пункты ниже требуют явного выбора владельца до публичного релиза или до затрагивающего их milestone.

## OD-001 — License of Project Forge source code

**Почему важно:** публичный GitHub repository без LICENSE не предоставляет другим людям явного права использовать, изменять или распространять код.

**Варианты:**
- Proprietary / All Rights Reserved — код публично просматриваемый, но права использования ограничены.
- Apache-2.0 — permissive open source с явным patent grant.
- MIT — короткая permissive open source license.
- Dual license — open source core плюс отдельные коммерческие условия для дополнительных компонентов.

**Рекомендация:** не добавлять LICENSE автоматически до решения владельца. До выбора считать исходный код All Rights Reserved по умолчанию и не включать сторонние assets/code без проверенной лицензии.

## OD-002 — Product and revenue model

**Вопрос:** будет ли Forge полностью бесплатным, open source, коммерческим или гибридным продуктом?

**Рекомендация для обсуждения:** локальные функции редактора и runtime не должны требовать облачной подписки. Облачные AI-провайдеры могут оплачиваться напрямую пользователем соответствующему provider; локальные модели остаются доступными без обязательного аккаунта Forge. Это предложение, не принятое решение.

## OD-003 — Official support matrix

**Текущий baseline:** Windows 11 x64 — официальный desktop target; Windows 10 22H2 — legacy compatibility target; Linux/macOS/Web — последующие milestones.

**Рекомендация:** не расширять официальную матрицу, пока нет clean-build и E2E evidence для каждой ОС.

## OD-004 — Documentation language

**Рекомендация:** русский — основной язык объяснений и руководства пользователя; английский — имена API, идентификаторы, код и терминология. Английская версия документации может добавляться после стабилизации соответствующего документа.

## OD-005 — Telemetry and crash reports

**Текущий baseline:** telemetry off by default; crash report upload only after explicit consent.

**Рекомендация:** сохранить эти настройки как постоянный принцип продукта. Это не требует дополнительного выбора, если владелец не захочет изменить политику.

## OD-006 — Community plugin distribution

**Текущий baseline:** local-first library; установка из локального пакета обязательна; онлайн-каталог необязателен.

**Рекомендация:** не вводить обязательный аккаунт или удалённый каталог для установки локальных пакетов.

## OD-007 — Asset and template licensing

**Текущий baseline:** каждый bundled asset/template/plugin имеет явную license/provenance record; отсутствие подтверждённых прав блокирует включение в официальный пакет.

**Рекомендация:** сохранить строгую политику; не использовать случайные изображения, звуки, модели или код только потому, что они доступны в интернете.

## OD-008 — Primary C# Game SDK interaction style

**Решение владельца (21 декабря 2026): Approved.**

- Entity/Behaviour facade — основной пользовательский C# API.
- Advanced ECS API — отдельный профессиональный уровень с typed queries, systems и явным read/write access.
- Оба уровня используют одну внутреннюю ECS; отдельная объектная runtime-система не создаётся.
- Archetype/chunk storage остаётся внутренней деталью реализации.

Продуктовое направление выбрано. Query lifetime, callback-scoped SystemContext, scheduling phases and structural command barriers теперь описаны как Draft contracts. Exact public signatures and exception/result conventions remain Draft proposals; compiler/API analyzer validation and contract tests are implementation-stage gates after documentation approval. The public SDK is not frozen and must be frozen before its first stable package.

## Когда нужно вернуться к решениям

- OD-001 — до первого публичного релиза или внешнего вклада.
- OD-002 — до объявления продукта/публикации коммерческих условий.
- OD-003 — перед release candidate каждой платформы.
- OD-008 — до заморозки публичного C# Game SDK API и первых стабильных script examples.
- OD-004 — перед публикацией пользовательского руководства.
- OD-005–OD-007 — проверять при подготовке installer, plugin library и bundled content.


## OD-009 — TDD 1.2 documentation baseline approval

**Решение владельца (21 декабря 2026): Approved.** Владелец проекта явно согласовал TDD 1.2 и supporting specifications как основу дальнейшей разработки. Это решение утверждает документационный baseline, но **не является разрешением начать реализацию**; для старта M1 требуется отдельное явное разрешение владельца.


## OD-010 — Authorization to begin implementation

**Решение владельца (21 декабря 2026): Approved.** Владелец проекта явно разрешил начать реализацию Project Forge по согласованному TDD 1.2, начиная с M1 — build infrastructure. Разрешение покрывает внутреннюю разработку в репозитории и не отменяет отдельные проверки происхождения/лицензий сторонних зависимостей, решения OD-001/OD-002 или release gates. Реализация ведётся в ветке `implementation/m1-build-infrastructure`; изменения в `main` не вносятся напрямую.
