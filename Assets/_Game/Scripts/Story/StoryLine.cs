namespace TheLastSignal.Story
{
    /// <summary>
    /// The approved text of REVISION-03. Tony is the player, Morgan the companion. Seconds count from the first line of the
    /// opening, or from the moment the helicopter comes in.
    /// </summary>
    internal readonly struct StoryLine
    {
        internal readonly string Id, Speaker, Turkish, English;
        internal readonly float Start, End;
        internal float Seconds => End - Start;

        private StoryLine(string id, string speaker, float start, float end, string tr, string en)
        {
            Id = id;
            Speaker = speaker;
            Start = start;
            End = end;
            Turkish = tr;
            English = en;
        }

        internal static readonly StoryLine[] Opening =
        {
            new("OP_01", "Morgan", 0f, 4f, "Bu eski yol hastaneye çıkıyor, değil mi?", "This old road leads to the hospital, right?"),
            new("OP_02", "Tony", 4f, 8.5f, "Çıkar. Ama telsizdeki ses eski bir kayıt olabilir.", "Yeah. But that voice on the radio could be a recording."),
            new("OP_03", "Morgan", 8.5f, 11f, "İkincisinde öksürdü.", "They coughed the second time."),
            new("OP_04", "Tony", 11f, 12.5f, "Ne?", "What?"),
            new("OP_05", "Morgan", 12.5f, 16.5f, "İlkinde sadece “hastane” dedi. Öksürmedi.", "The first time, they just said “hospital.” No cough."),
            new("OP_06", "Tony", 16.5f, 20f, "İyi de oraya varınca ne yapacağız?", "Okay, but what do we do when we get there?"),
            new("OP_07", "Morgan", 20f, 24f, "Annemin defterindeki balığı hatırlıyor musun?", "Remember the fish in Mum’s notebook?"),
            new("OP_08", "Tony", 24f, 26.5f, "Hastanenin çatısındaki mi?", "The one on the hospital roof?"),
            new("OP_09", "Morgan", 26.5f, 31.5f, "Antenmiş. Ne bileyim, salgın çıktığında üç yaşındaydım.", "It’s an antenna. I was only three when the outbreak hit!"),
            new("OP_10", "Tony", 31.5f, 35f, "On iki yıl geçti. Hâlâ balık diyorsun.", "Twelve years later, it’s still a fish to you."),
            new("OP_11", "Morgan", 35f, 37.5f, "Annem de öyle derdi.", "Mum called it that too."),
            new("OP_12", "Morgan", 37.5f, 41.5f, "Çatıdaki verici çalışırsa yardım isteriz.", "If the rooftop transmitter works, we can call for help."),
            new("OP_13", "Tony", 41.5f, 45f, "Peki, Morgan. Ama gözümün önünden ayrılma.", "Okay, Morgan. Stay where I can see you."),
            new("OP_14", "Morgan", 45f, 47.5f, "Sen de, tamam mı?", "You too, okay?"),
        };

        internal static readonly StoryLine[] ShortOpening =
        {
            new("OPS_01", "Morgan", 0f, 4f, "Şu eski yoldan hastaneye gideriz, değil mi?", "This old road takes us to the hospital, right?"),
            new("OPS_02", "Tony", 4f, 8f, "Evet. Ya telsizdeki ses eski bir kayıtsa?", "Yeah. What if that voice on the radio is a recording?"),
            new("OPS_03", "Morgan", 8f, 12f, "Annemin defterinde çatıda bir anten var.", "Mum drew an antenna on the roof in her notebook."),
            new("OPS_04", "Tony", 12f, 16f, "Morgan, salgının üstünden on iki yıl geçti.", "Morgan, it’s been twelve years since the outbreak."),
            new("OPS_05", "Morgan", 16f, 19f, "Biliyorum. O zaman üç yaşındaydım.", "I know. I was three back then."),
            new("OPS_06", "Morgan", 19f, 24f, "Verici hâlâ çalışıyorsa yardım isteyebiliriz.", "If the transmitter still works, we can call for help."),
            new("OPS_07", "Tony", 24f, 27.5f, "Peki. Gözümün önünden ayrılma.", "Okay. Stay where I can see you."),
            new("OPS_08", "Morgan", 27.5f, 30f, "Sen de, tamam mı?", "You too, okay?"),
        };

        internal static readonly StoryLine[] Finale =
        {
            new("FN_01", "Morgan", 0.5f, 2f, "Korktum.", "I was scared."),
            new("FN_02", "Tony", 2f, 3.5f, "Ben de.", "Me too."),
            new("FN_03", "Morgan", 3.5f, 6f, "Gözümün önünden ayrılma.", "Stay where I can see you."),
            new("FN_04", "Tony", 6f, 8f, "Söz. Beraber gidiyoruz.", "I promise. We go together."),
        };

        internal static readonly StoryLine[] ShortFinale =
        {
            new("FNS_01", "Morgan", 4f, 6f, "Beni görüyor musun?", "Can you see me?"),
            new("FNS_02", "Tony", 6f, 8f, "Görüyorum. Yanındayım.", "I can. I’m right here."),
        };
    }
}
