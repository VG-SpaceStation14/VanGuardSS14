# Copyright (c) 2024-2026 Starlight
# Copyright (c) 2025 Moffstation
# Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
# Modular HUD origin: Moffstation (moff-station/moff-station-14), MIT; see Resources/Licenses/Moffstation-MIT.txt.
# Verbs
modularhud-verb-insert-module = Вставить модуль
modularhud-verb-insert-module-message = Вставляет { $module } в { $hud }.
modularhud-verb-insert-module-error-fails-requirements = Этот модуль ({ $module }) несовместим с { $hud }.
modularhud-verb-insert-module-error-slots-full = { $hud } уже заполнен.
modularhud-verb-remove-modules = Извлечь модули
modularhud-verb-remove-modules-message = Извлекает модули из { $hud }.
modularhud-verb-remove-modules-error-missing-tool-quality = Для этого нужен инструмент с качеством {$quality}.
modularhud-verb-remove-modules-error-no-modules-to-remove = { $hud } уже пуст.

# Examine
modularhud-examine-capacity = Всего вмещает { $capacity ->
  [1] [bold]один[/bold] модуль
  *[other] [bold]{ $capacity }[/bold] модулей
}.
modularhud-examine-no-modules = Модулей нет.
modularhud-examine-modules-header = Установленные модули:
modularhud-examine-module-item = - [bold]{$module}[/bold]

# Module requirements
modular-hud-requirement-full-coverage = Требуются очки, полностью закрывающие глаза
modular-hud-requirement-goggles = Этот модуль требует модульные HUD-очки.
