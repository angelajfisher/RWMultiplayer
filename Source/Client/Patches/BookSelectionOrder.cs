using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class BookSelectionOrder
{
    internal static List<T> Order<T>(IEnumerable<T> candidates, Func<T, int> id) =>
        candidates.OrderBy(id).ToList();
}
