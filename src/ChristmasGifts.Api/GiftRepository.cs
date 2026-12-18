using System.Collections.Concurrent;

namespace ChristmasGifts.Api;

public interface IGiftRepository
{
    void Add(GiftList list);
    GiftList? Find(Guid id);
}

public class InMemoryGiftRepository : IGiftRepository
{
    private readonly ConcurrentDictionary<Guid, GiftList> _lists = new();
    public void Add(GiftList list) => _lists[list.Id] = list;
    public GiftList? Find(Guid id) => _lists.GetValueOrDefault(id);
}
