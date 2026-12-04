using System.Collections.Generic;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;

internal static class MetadataResultExtension
{
    public static void AddActor<T>(this MetadataResult<T> result, PersonInfo person)
    {
        if (result == null || person == null || string.IsNullOrWhiteSpace(person.Name))
        {
            return;
        }

#if __EMBY__
        if (result.People == null)
        {
            result.People = new List<PersonInfo>();
        }

        result.People.Add(person);
#else
        result.AddPerson(person);
#endif
    }
}
