namespace trrp_lab2
{
    public class DenormalizedTvShow
    {
        public string TvShowName { get; set; }
        public int TvShowYear { get; set; }
        public string EpisodeName { get; set; }
        public int EpisodeSeason { get; set; }
        public int EpisodeNumber { get; set; }
        public string CharacterName { get; set; }
        public string ActorName { get; set; }
    }

    public class TvShow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int Year { get; set; }
    }

    public class Episode
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int Season { get; set; }
        public int Number { get; set; }
        public int TvShowId { get; set; }
    }

    public class Actor
    {
        public int Id { get; set; }
        public string Name { get; set; }
    }

    public class Character
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int ActorId { get; set; }
    }

    public class M2MEpisodeCharacter
    {
        public int EpisodeId { get; set; }
        public int CharacterId { get; set; }
    }
}
