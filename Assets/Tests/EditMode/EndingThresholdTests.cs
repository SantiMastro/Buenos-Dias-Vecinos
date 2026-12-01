using BuenosDias.Config;
using NUnit.Framework;

namespace BuenosDias.Tests
{
    /// <summary>
    /// Qué final sale al caer la noche. Cada final lee SU número:
    /// la crucifixión mira la comitiva que queda atrás, y la ascensión mira las
    /// conversiones totales del día.
    ///
    /// La ascensión antes se medía con la comitiva, y quien convertía 10 y perdía
    /// 3 en el camino no ascendía: en la práctica hacían falta ~15 conversiones.
    /// Desde el playtest de diciembre alcanzan 10 conversiones.
    /// </summary>
    public sealed class EndingThresholdTests
    {
        [Test]
        public void Sin_nadie_atras_sale_la_crucifixion()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.Crucifixion, config.ResolveEnding(0, 0, null));
        }

        [Test]
        public void Con_diez_conversiones_sale_la_ascension()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.Ascension, config.ResolveEnding(10, 10, null));
        }

        [Test]
        public void En_el_medio_se_hizo_de_noche()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.SeHizoDeNoche, config.ResolveEnding(5, 5, null));
        }

        /// <summary>
        /// El corazón del cambio: perder seguidores en el camino ya no quita la
        /// ascensión. Diez conversiones con siete atrás ascienden.
        /// </summary>
        [Test]
        public void Perder_seguidores_en_el_camino_no_quita_la_ascension()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.Ascension, config.ResolveEnding(7, 10, null),
                "Diez conversiones ascienden aunque queden siete atrás.");
        }

        [Test]
        public void Nueve_conversiones_no_alcanzan_aunque_haya_comitiva()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.SeHizoDeNoche, config.ResolveEnding(9, 9, null));
        }

        /// <summary>Quedarse solo crucifica, por más conversiones que haya habido.</summary>
        [Test]
        public void Sin_nadie_atras_crucifica_aunque_haya_convertido_diez()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.Crucifixion, config.ResolveEnding(0, 10, null));
        }

        [Test]
        public void Una_religion_que_no_asciende_cae_al_final_del_medio()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);
            ReligionDefinition terrenal = ConfigFactory.Religion(canAscend: false);

            Assert.AreEqual(EndingKind.SeHizoDeNoche, config.ResolveEnding(20, 20, terrenal));
        }

        [Test]
        public void Una_religion_que_asciende_si_llega_a_la_ascension()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 1, ascensionAtLeast: 10);
            ReligionDefinition celestial = ConfigFactory.Religion(canAscend: true);

            Assert.AreEqual(EndingKind.Ascension, config.ResolveEnding(20, 20, celestial));
        }

        [Test]
        public void El_umbral_de_crucifixion_se_respeta_hacia_arriba()
        {
            GameConfig config = ConfigFactory.Game(crucifixionBelow: 3, ascensionAtLeast: 10);

            Assert.AreEqual(EndingKind.Crucifixion, config.ResolveEnding(2, 2, null));
            Assert.AreEqual(EndingKind.SeHizoDeNoche, config.ResolveEnding(3, 3, null));
        }
    }
}
