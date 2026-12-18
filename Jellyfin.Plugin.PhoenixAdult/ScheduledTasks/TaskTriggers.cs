using System;
using MediaBrowser.Model.Tasks;

namespace PhoenixAdult.ScheduledTasks
{
    internal static class TaskTriggers
    {
        public static TaskTriggerInfo Startup()
#if __EMBY__
            => new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerStartup };
#else
            => new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
#endif

        public static TaskTriggerInfo Interval(TimeSpan interval)
#if __EMBY__
            => new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerInterval, IntervalTicks = interval.Ticks };
#else
            => new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = interval.Ticks };
#endif

        public static TaskTriggerInfo Weekly(DayOfWeek dayOfWeek, TimeSpan timeOfDay)
#if __EMBY__
            => new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerWeekly, DayOfWeek = dayOfWeek, TimeOfDayTicks = timeOfDay.Ticks };
#else
            => new TaskTriggerInfo { Type = TaskTriggerInfoType.WeeklyTrigger, DayOfWeek = dayOfWeek, TimeOfDayTicks = timeOfDay.Ticks };
#endif
    }
}
