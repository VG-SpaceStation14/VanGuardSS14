# Управление визором
tactical-visor-model-a = FV-22-A
tactical-visor-model-b = FV-22-B
tactical-visor-wear-first = Наденьте визор, чтобы включить его.
tactical-visor-emp-lockout = Электроника визора всё ещё восстанавливается после импульса.
tactical-visor-enable-filter = Включить фосфорный фильтр
tactical-visor-disable-filter = Выключить фосфорный фильтр

# Дисплей носителя
tactical-visor-terminal = FIELD/OS · ЛОКАЛЬНО
tactical-visor-terminal-linked = FIELD/OS · СВЯЗЬ
tactical-visor-terminal-jammed = FIELD/OS · ПОДАВЛЕНО
tactical-visor-boot = ЗАПУСК ОПТИКИ
tactical-visor-id = ID
tactical-visor-role-label = РОЛЬ
tactical-visor-unregistered = Не зарегистрирован
tactical-visor-no-assignment = Нет назначения
tactical-visor-no-squad = Нет отряда
tactical-visor-role-pending = Подключение…
tactical-visor-no-signal = Нет сигнала
tactical-visor-position = КАРТА  X { $x }   Y { $y }
tactical-visor-no-fix = КАРТА  НЕТ ФИКСАЦИИ
tactical-visor-cell = ЗАРЯД { $charge }%
tactical-visor-no-cell = НЕТ БАТАРЕИ

# Дисплей отряда
tactical-visor-squad-header = СВЯЗЬ ОТРЯДА · { $count }/{ $max }
tactical-visor-managed-header = ОТРЯД { $squad } · { $count }/{ $max }
tactical-visor-awaiting-members = Ожидание бойцов
tactical-visor-squad-connecting = Получение сигнала отряда…
tactical-visor-jammed = Сигнал отряда подавлен.
tactical-visor-squad-range = { $meters } м
tactical-visor-squad-triage =
    { $condition ->
        [Hurt] РАНЕН
        [Critical] КРИТ
        [Dead] МЁРТВ
       *[other] НЕИЗВЕСТНО
    }
tactical-visor-squad-offline = НЕ В СЕТИ
tactical-visor-squad-other-map = ВНЕ КАРТЫ
tactical-visor-nameplate-alert = { $status } · { $name }

# Роли и обозначения отряда
tactical-visor-assign-roles = Назначить роли отряда
tactical-visor-roles-title = Field/OS · Роли отряда
tactical-visor-role-member-slot = { $name } (связь { $slot })
tactical-visor-role-member-status =
    { $condition ->
        [Healthy] { $name } · Здоров
        [Hurt] { $name } · Ранен
        [Critical] { $name } · Критическое
        [Dead] { $name } · Мёртв
       *[other] { $name } · Нет данных о здоровье
    }
tactical-visor-role-name =
    { $role ->
        [Captain] Капитан
        [SquadLeader] Командир отряда
        [FireteamLeader] Командир боевой группы
        [Frontline] Передовая
        [Support] Поддержка
        [Medic] Медик
       *[Member] Боец
    }
tactical-visor-role-badge =
    { $role ->
        [Captain] CPT
        [SquadLeader] SL
        [FireteamLeader] FTL
        [Frontline] FRT
        [Support] SUP
        [Medic] MED
       *[Member] MBR
    }
tactical-visor-unit-code = { $platoon }-{ $squad }{ $team }
tactical-visor-position-role = { $unit } · { $role }
tactical-visor-fireteam = Боевая группа { $team }
tactical-visor-fireteam-badge = { $team } { $badge }
tactical-visor-officer =
    { $officer ->
        [PlatoonCommander] Командир взвода
        [PlatoonSergeant] Сержант взвода
       *[None] Нет
    }

# Полевое сопряжение
tactical-visor-link-id = { $name } ({ $job })
tactical-visor-link-success = Ваш ID: { $local }. Связано с { $peer }.
tactical-visor-link-already = Уже связано. Ваш ID: { $local }. ID напарника: { $peer }.
tactical-visor-link-check-cell = Ваш ID: { $local }. Связано с выключенным визором. Проверьте его батарею.
tactical-visor-link-awaiting-power = Ваш ID: { $local }. Связано. Второму носителю нужно включить визор.
tactical-visor-link-other-squad = Этот визор уже принадлежит другому отряду.
tactical-visor-link-incompatible = { tactical-visor-model-a } и { tactical-visor-model-b } используют несовместимые сети отрядов.
tactical-visor-link-full = Все { $max } связей отряда заняты.
tactical-visor-link-emp = Связь не удалась. Визор восстанавливается после ЭМИ.
tactical-visor-link-managed = Этот визор зарегистрирован. Используйте консоль администрации, чтобы сменить отряд или освободить его для сопряжения мультитулом.
tactical-visor-leave = Покинуть отряд визора
tactical-visor-left = Визор отключён от отряда.
tactical-visor-link-offline = Не в сети
tactical-visor-roster-entry = { $role } · { $id }

# Администрация визоров
tactical-visor-unassigned = Не назначен
tactical-visor-console-title = Администрация визоров
tactical-visor-console-hint = Приложите визор к консоли, чтобы зарегистрировать его.
tactical-visor-console-loading = Получение назначений визоров…
tactical-visor-console-refresh = Обновить
tactical-visor-console-sync-failed = Нет ответа. Нажмите «Обновить», чтобы повторить.
tactical-visor-console-registered-count = Зарегистрированные визоры · { $count }
tactical-visor-console-registered = Визор #{ $number } зарегистрирован в этой консоли.
tactical-visor-power-hint = Ваш визор выключен. Используйте «Переключить тактический визор», чтобы делиться позицией и состоянием с отрядом.
tactical-visor-console-tag = На бирке регистрации указан #{ $number }.
tactical-visor-console-no-power = Считыватель регистрации не получает питание.
tactical-visor-console-unit = #{ $number } · { $name }
tactical-visor-console-model = { $model } · { $visor }
tactical-visor-console-squad-label = Назначение отряда
tactical-visor-console-role-label = Роль
tactical-visor-console-squad = Отряд { $number }
tactical-visor-console-new-squad = Создать отряд
tactical-visor-console-new-platoon = Создать взвод { $number }
tactical-visor-console-add-squad = Новый отряд во взводе { $number }
tactical-visor-console-unit-heading = Взвод { $platoon } · Отряд { $squad }
tactical-visor-console-fireteam-label = Боевая группа
tactical-visor-console-lock = Закрепить за консолью
tactical-visor-console-lock-hint = Пока визор закреплён, только эта консоль может менять его роль, боевую группу или отряд.
tactical-visor-console-locked = Назначение этого визора закреплено за консолью администрации.
tactical-visor-console-officer-label = Назначение во взводе
tactical-visor-console-officer-hint = Назначение командира или сержанта взвода переносит этот титул с текущего владельца во взводе.
tactical-visor-console-release = Освободить визор
tactical-visor-console-confirm-release = Подтвердить освобождение
