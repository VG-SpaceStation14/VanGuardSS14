## Anatomy parts
vg-anatomy-part-torso = торс
vg-anatomy-part-head = голова
vg-anatomy-part-armleft = левая рука
vg-anatomy-part-armright = правая рука
vg-anatomy-part-handleft = левая кисть
vg-anatomy-part-handright = правая кисть
vg-anatomy-part-legleft = левая нога
vg-anatomy-part-legright = правая нога
vg-anatomy-part-footleft = левая стопа
vg-anatomy-part-footright = правая стопа
vg-anatomy-part-tail = хвост
vg-anatomy-part-wing = крылья

## Anatomy diagnostics
vg-anatomy-status-missing = отсутствует
vg-anatomy-status-ok = в порядке
vg-anatomy-status-light = лёгкие повреждения
vg-anatomy-status-moderate = средние повреждения
vg-anatomy-status-severe = тяжёлые повреждения
vg-anatomy-status-critical = критические повреждения
vg-anatomy-status-bleeding = кровотечение
vg-anatomy-status-fractured = перелом
vg-health-examine-header = [bold]Состояние частей тела:[/bold]

## Surgery tools
vg-surgery-tool-scalpel = скальпель
vg-surgery-tool-hemostat = гемостат
vg-surgery-tool-retractor = ретрактор
vg-surgery-tool-cautery = прижигатель
vg-surgery-tool-saw = пила
vg-surgery-tool-drill = дрель

## Surgery steps and procedures
vg-surgery-step-incision = разрез
vg-surgery-step-close = ушивание
vg-surgery-step-clamp = зажим сосудов
vg-surgery-step-cavity = вскрытие полости
vg-surgery-step-saw = отпиливание
vg-surgery-open-incision = разрез
vg-surgery-close-incision = закрыть разрез
vg-surgery-clamp-bleeders = зажать кровотечение
vg-surgery-open-cavity = вскрыть полость
vg-surgery-amputate = ампутация

## Surgery messages
vg-surgery-step-remove-organ = извлечение органа
vg-surgery-step-insert-organ = установка органа
vg-surgery-remove-heart = извлечь сердце
vg-surgery-insert-heart = установить сердце
vg-surgery-remove-lungs = извлечь лёгкие
vg-surgery-insert-lungs = установить лёгкие
vg-surgery-remove-liver = извлечь печень
vg-surgery-insert-liver = установить печень
vg-surgery-remove-stomach = извлечь желудок
vg-surgery-insert-stomach = установить желудок
vg-surgery-remove-kidneys = извлечь почки
vg-surgery-insert-kidneys = установить почки
vg-surgery-remove-brain = извлечь мозг
vg-surgery-insert-brain = установить мозг
vg-surgery-tool-suture = медицинская нить
vg-surgery-tool-bone-setter = костоправ
vg-surgery-step-suture = ушивание нитью
vg-surgery-step-tend-brute = обработка тупых ран
vg-surgery-step-tend-burn = обработка ожогов
vg-surgery-tend-brute = обработать тупые раны
vg-surgery-tend-burn = обработать ожоги
vg-surgery-step-set-fracture = вправление перелома
vg-surgery-fix-fracture = вправить перелом
vg-surgery-suture-incision = ушить разрез нитью
vg-surgery-insert-failed = не удалось установить орган
vg-surgery-scream = кричит от боли!
vg-surgery-awake = пациент в сознании и кричит от боли
vg-surgery-unsterile = операция проводится без перчаток или маски — рана загрязнена
vg-surgery-anesthetized = Пациент под наркозом
vg-surgery-awake-warning = Пациент в сознании: будет кричать от боли
vg-surgery-verb = Оперировать
vg-surgery-window-title = Хирургия
vg-surgery-tab-parts = Части тела
vg-surgery-tab-surgeries = Операции
vg-surgery-tab-steps = Шаги
vg-surgery-step-wrong-state = Сейчас этот шаг недоступен
vg-surgery-part-missing = Части нет
vg-surgery-part-severed = Отчленена
vg-surgery-bleeding = кровотечение
vg-surgery-fractured = перелом
vg-surgery-no-procedures = Нет доступных операций
vg-surgery-need-tool = Нужен хирургический инструмент
vg-surgery-need-lying = Пациент должен лежать или быть пристёгнут
vg-surgery-need-part = Нужна отчленённая часть в руке
vg-surgery-invalid = Операция невозможна
vg-surgery-start = Вы начинаете: { $step }
vg-surgery-complete = Операция завершена: { $procedure }
vg-surgery-cancelled = Операция прервана
vg-surgery-step-done = Шаг завершён: { $step }
vg-surgery-severed = { $part } отчленена
vg-surgery-attached = { $part } пришита
vg-surgery-wrong-part = Это не та часть
vg-surgery-need-organ = Нужен подходящий орган в руке
vg-surgery-too-far = Слишком далеко
vg-surgery-tool-empty = В инструменте закончился материал
vg-surgery-cannot-interact = Вы не можете взаимодействовать с пациентом
vg-surgery-need-uncover = Освободите операционную область от одежды
vg-surgery-nothing-to-treat = Больше нечего обрабатывать
vg-surgery-step-needs-limb = нужна часть: { $part }

## Blood
vg-blood-a-positive = A+
vg-blood-a-negative = A-
vg-blood-b-positive = B+
vg-blood-b-negative = B-
vg-blood-ab-positive = AB+
vg-blood-ab-negative = AB-
vg-blood-o-positive = O+
vg-blood-o-negative = O-
vg-blood-copper = медная кровь
vg-blood-insect = кровь насекомого
vg-blood-ammonia = аммиачная кровь
vg-blood-sulfur = серная кровь
vg-blood-sap = сок
vg-blood-slime = слизь
vg-blood-sugar = сироп
vg-blood-incompatible = Кровь несовместима! Реакция агглютинации.
vg-blood-transfused = Перелито { $amount } ед. крови
vg-blood-pack-empty = Пакет пуст

## Health report
vg-health-report-title = Состояние частей тела:
vg-health-report-line = { $part }: { $integrity }%{ $bleeding }
vg-health-report-bleeding = " (кровотечение)"
health-analyzer-window-limb-line = { $part }: { $integrity }%{ $bleeding }
health-analyzer-window-limb-bleeding = " (кровотечение)"

## Targeting
vg-targeting-window-title = Прицеливание
vg-targeting-unavailable = недоступно

## Entity names for VanGuard medical prototypes
ent-VGBloodPackBase = пакет крови
ent-VGBloodPackAPositive = пакет крови (A+)
ent-VGBloodPackANegative = пакет крови (A-)
ent-VGBloodPackBPositive = пакет крови (B+)
ent-VGBloodPackBNegative = пакет крови (B-)
ent-VGBloodPackABPositive = пакет крови (AB+)
ent-VGBloodPackABNegative = пакет крови (AB-)
ent-VGBloodPackOPositive = пакет крови (O+)
ent-VGBloodPackONegative = пакет крови (O-)
ent-VGBloodPackCopper = пакет медной крови
ent-VGBloodPackInsect = пакет крови насекомого
ent-VGBloodPackAmmonia = пакет аммиачной крови
ent-VGBloodPackSulfur = пакет серной крови
ent-VGBloodPackSap = пакет сока
ent-VGBloodPackSlime = пакет слизи
ent-VGBloodPackSugar = пакет сиропа
ent-OrganVGTailVulpkanin = хвост вульпканина
ent-OrganVGTailTajaran = хвост таярана
ent-OrganVGTailReptilian = хвост рептилоида
ent-OrganVGTailVox = хвост вокса
ent-OrganVGWingMoth = крылья мотылька

ent-VGProstheticArmLeft = универсальный протез левой руки
    .desc = Искусственная левая рука, заменяющая утраченную конечность.
ent-VGProstheticArmRight = универсальный протез правой руки
    .desc = Искусственная правая рука, заменяющая утраченную конечность.
ent-VGProstheticHandLeft = универсальный протез левой кисти
    .desc = Искусственная левая кисть, заменяющая утраченную конечность.
ent-VGProstheticHandRight = универсальный протез правой кисти
    .desc = Искусственная правая кисть, заменяющая утраченную конечность.
ent-VGProstheticLegLeft = универсальный протез левой ноги
    .desc = Искусственная левая нога, заменяющая утраченную конечность.
ent-VGProstheticLegRight = универсальный протез правой ноги
    .desc = Искусственная правая нога, заменяющая утраченную конечность.
ent-VGProstheticFootLeft = универсальный протез левой стопы
    .desc = Искусственная левая стопа, заменяющая утраченную конечность.
ent-VGProstheticFootRight = универсальный протез правой стопы
    .desc = Искусственная правая стопа, заменяющая утраченную конечность.

ent-VGBoneSetter = костоправ
    .desc = Хирургический инструмент для вправления переломов.

vg-surgery-step-tend-all-brute = обработка всех тупых ран
vg-surgery-step-tend-all-burn = обработка всех ожогов
vg-surgery-tend-all-brute = обработать все тупые раны
vg-surgery-tend-all-burn = обработать все ожоги
vg-surgery-step-attach-limb = присоединить конечность
vg-surgery-attach-armleft = прикрепить левую руку
vg-surgery-attach-armright = прикрепить правую руку
vg-surgery-attach-handleft = прикрепить левую кисть
vg-surgery-attach-handright = прикрепить правую кисть
vg-surgery-attach-legleft = прикрепить левую ногу
vg-surgery-attach-legright = прикрепить правую ногу
vg-surgery-attach-footleft = прикрепить левую стопу
vg-surgery-attach-footright = прикрепить правую стопу
vg-surgery-attach-tail = прикрепить хвост
vg-surgery-attach-wing = прикрепить крыло
