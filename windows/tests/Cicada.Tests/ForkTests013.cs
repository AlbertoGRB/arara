// Tests for the Copiloto de Conversa fork's meeting names (013): the people the meeting app shows
// (its list of participants and its captions) and which voice is whose name.
using Cicada;

static partial class Tests
{
    static readonly List<string> People013 = ["Maria Silva", "João Souza"];

    public static void TheMeetingsNamesComeClean()
    {
        Equal("Maria Silva", MeetingPeople.Clean("Maria Silva (Host)"), "a tag goes");
        Equal("João Souza", MeetingPeople.Clean("João Souza · Apresentando"), "after a bullet too");
        Equal(null, MeetingPeople.Clean("Você"), "the app's own word");
        Equal(null, MeetingPeople.Clean("Turn off microphone (ctrl + d)"), "a button");
        Equal("Maria Silva,João", string.Join(",", MeetingPeople.List(["Maria Silva (Host)", "maria silva", "Alberto Gabriel (Você)", "João", "Participantes"])), "no repeats, not me, not the panel's title");
    }

    public static void ASpokenNameFindsItsParticipant()
    {
        Equal("Maria Silva", MeetingPeople.Match("Maria", People013), "the only Maria");
        Equal("Maria Silva", MeetingPeople.Match("maria silva", People013), "the same name");
        Equal("João Souza", MeetingPeople.Match("Joao", People013), "without the accent");
        Equal(null, MeetingPeople.Match("Maria", ["Maria Silva", "Maria Lima"]), "two Marias: nobody");
        Equal(null, MeetingPeople.Match("Ana", People013), "not on the list");
    }

    public static void TheWordHandedByNameIsAClue()
    {
        Equal("Maria Silva", MeetingPeople.Addressed("Maria, what do you think?", People013), "a name first");
        Equal("João Souza", MeetingPeople.Addressed("Over to you, João.", People013), "handing over");
        Equal("Maria Silva", MeetingPeople.Addressed("Any questions, Maria?", People013), "asking last");
        Equal(null, MeetingPeople.Addressed("Thanks, Maria.", People013), "thanks comes after she spoke");
        Equal(null, MeetingPeople.Addressed("I agree with Maria on that", People013), "talking about her");
    }

    public static void CaptionsAreReadAsWhoSaidWhat()
    {
        var meet = MeetingPeople.Pairs(["Maria Silva", "So what is your main stack today", "João Souza", "And how do you test it"], People013);
        Equal("Maria Silva|So what is your main stack today;João Souza|And how do you test it", string.Join(";", meet.Select(p => $"{p.Name}|{p.Text}")), "a name, then its text");
        var zoom = MeetingPeople.Pairs(["Maria Silva: So what is your stack?"], People013);
        Equal("Maria Silva|So what is your stack?", string.Join(";", zoom.Select(p => $"{p.Name}|{p.Text}")), "name: text on one line");
        var noList = MeetingPeople.Pairs(["Priya Nair", "We use Kotlin mostly.", "Okay.", "Right, and the tests?"], []);
        Equal("Priya Nair|We use Kotlin mostly.;Priya Nair|Right, and the tests?", string.Join(";", noList.Select(p => $"{p.Name}|{p.Text}")), "without a list, a name by its shape; one word is too short to say");
        Equal(0, MeetingPeople.Pairs(["So what is your stack"], People013).Count, "text before any name: nobody's");
    }

    static TranscriptLine Them013(string id, int voice, string src) => new() { Id = id, Speaker = "them", Src = src, Voice = voice, SrcLang = "en" };

    public static void TheCaptionsNameAVoiceAfterTwoLines()
    {
        var c = new CaptionVotes();
        c.Saw([("Maria Silva", "So what is your main stack today")], 0);
        Equal(null, c.Heard(Them013("h1", 2, "So what is your main stack today?"), 1, People013), "one line: not yet");
        c.Saw([("Maria Silva", "So what is your main stack today and how do you deploy it")], 3);
        Equal("Maria Silva", c.Heard(Them013("h2", 2, "And how do you deploy it?"), 4, People013), "two lines held by her captions");
        Equal(null, c.Heard(Them013("h3", 2, "So what is your main stack today?"), 5, People013), "said once");
        Equal(null, c.Heard(Them013("h4", 3, "We are hiring for the platform team"), 6, People013), "a line no caption holds");
        c.Saw([("João Souza", "And how do you deploy it")], 7);
        Equal(null, c.Heard(Them013("h5", 4, "And how do you deploy it?"), 8, People013), "two names hold it alike: no vote");
        Equal(null, c.Heard(Them013("h6", 4, "And how do you deploy it?"), 200, People013), "old captions are gone");
    }

    public static void ALineThatGrowsVotesOnce()
    {
        var c = new CaptionVotes();
        c.Saw([("Maria Silva", "So what is your main stack today and how do you deploy it")], 0);
        Equal(null, c.Heard(Them013("h1", 2, "So what is your main"), 1, People013), "half a sentence");
        Equal(null, c.Heard(Them013("h1", 2, "So what is your main stack today"), 2, People013), "the same line, grown: still one vote");
        Equal("Maria Silva", c.Heard(Them013("h2", 2, "And how do you deploy it?"), 3, People013), "a second line settles it");
    }

    public static void ANameHandedOverHelpsTheNextVoice()
    {
        var c = new CaptionVotes();
        string? named = null;
        for (int i = 0; i < 4 && named is null; i++)
        {
            Equal(null, c.Heard(Them013($"a{i}", 1, "João, could you walk us through the plan?"), i * 20, People013), "the one who asks");
            named = c.Heard(Them013($"b{i}", 5, "Sure, let me share my screen first"), i * 20 + 3, People013);
        }
        Equal("João Souza", named, "four half votes for the voice that answered");

        // Four rounds of the same voice going on would be two votes, were they counted.
        var self = new CaptionVotes();
        for (int i = 0; i < 4; i++)
        {
            self.Heard(Them013($"a{i}", 1, "João, could you walk us through the plan?"), i * 20, People013);
            Equal(null, self.Heard(Them013($"b{i}", 1, "Whenever you are ready, take your time."), i * 20 + 2, People013), "the same voice going on gives no vote");
        }

        // One answer too late, then three in time: one and a half votes, two had the late one counted.
        var late = new CaptionVotes();
        late.Heard(Them013("a", 1, "João, could you walk us through the plan?"), 0, People013);
        late.Heard(Them013("c", 6, "Sure, let me share my screen"), 30, People013);
        for (int i = 0; i < 3; i++)
        {
            late.Heard(Them013($"d{i}", 1, "João, could you walk us through the plan?"), 31 + i * 3, People013);
            Equal(null, late.Heard(Them013($"e{i}", 6, "Sure, let me share my screen"), 33 + i * 3, People013), "an answer too late doesn't count");
        }
        late.Heard(Them013("f", 1, "João, could you walk us through the plan?"), 40, People013);
        Equal("João Souza", late.Heard(Them013("g", 6, "Sure, let me share my screen"), 42, People013), "the fourth in time does");
    }

    public static void TheMeetingKeepsItsParticipants()
    {
        var store = new SessionStore();
        var s = store.Begin();
        try
        {
            store.SetParticipants(s.Id, ["Maria Silva", "João Souza"]);
            store.SetParticipants(s.Id, ["João Souza", "Priya Nair"]);
            Equal("Maria Silva,João Souza,Priya Nair", string.Join(",", store.Get(s.Id)!.Participants!), "everyone who was there, in order");
            var md = SessionStore.Markdown(store.Get(s.Id)!);
            Check(md.Contains("Participantes: Maria Silva, João Souza, Priya Nair"), "in the meeting's file");
            Check(!SessionStore.Markdown(new Session { Title = "x", StartedAt = DateTimeOffset.Now }).Contains("Participantes"), "a meeting without a list: as before");
        }
        finally { store.Delete(s.Id); }
    }
}
