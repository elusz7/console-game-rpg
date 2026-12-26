using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Migrations;

public partial class RebuildOlympianBestiary : Migration
{
    private static readonly string[] Columns =
    [
        "Id", "Name", "Description", "Level", "ThreatLevel", "MonsterType", "DamageType", "IsCore", "Mythos", "CreatureFamily"
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Only replace the original core definitions. Stop rather than detach dependent data.
        migrationBuilder.Sql("""
            IF (SELECT COUNT(*) FROM dbo.Monsters WHERE IsCore = 1) <> 28
                OR (SELECT COUNT(*) FROM dbo.Monsters WHERE Id BETWEEN 1 AND 28 AND IsCore = 1) <> 28
                THROW 51000, 'Expected the original 28 core monster definitions.', 1;
            IF EXISTS (SELECT 1 FROM dbo.Monsters WHERE Id BETWEEN 29 AND 88)
                THROW 51001, 'Olympian monster IDs 29-88 are already occupied.', 1;
            IF EXISTS (SELECT 1 FROM dbo.Skills WHERE MonsterId BETWEEN 1 AND 28)
                OR EXISTS (SELECT 1 FROM dbo.Items WHERE MonsterId BETWEEN 1 AND 28)
                OR EXISTS (SELECT 1 FROM dbo.Monsters WHERE Id BETWEEN 1 AND 28 AND RoomId IS NOT NULL)
                THROW 51002, 'Original monsters have skill, treasure or room associations. Resolve these before replacing them.', 1;
            DELETE FROM dbo.Monsters WHERE Id BETWEEN 1 AND 28 AND IsCore = 1;
            """);

        migrationBuilder.InsertData(table: "Monsters", columns: Columns, values: new object[,]
        {
            // Minimum level 1
            { 29, "Kobalos", "A mischievous creature associated with tricks and deception.", 1, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Humanoid },
            { 30, "Cerastes", "A horned serpent that hides beneath sand.", 1, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 31, "Eidolon", "A phantom resembling a living or departed mortal.", 1, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Spirit },
            { 32, "Cercops", "A monkeylike trickster from the tales of Heracles.", 1, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Humanoid },
            { 33, "Harpy", "A winged being with the features of a woman and a bird.", 1, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 34, "Amphisbaena", "A serpent bearing a head at each end of its body.", 1, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 35, "Empusa", "A shapeshifting supernatural predator associated with Hecate.", 1, (int)ThreatLevel.High, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Fiend },
            { 36, "Centaur", "A being with a human torso and the body of a horse.", 1, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 37, "Orthrus", "The two-headed hound that guarded the cattle of Geryon.", 1, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 38, "Erymanthian Boar", "The boar captured by Heracles during his labors.", 1, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },

            // Minimum level 4
            { 39, "Pyrausta", "A legendary winged insect associated with fire.", 4, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Arthropod },
            { 40, "Mormo", "A frightening supernatural being from Greek folklore.", 4, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Fiend },
            { 41, "Hippalectryon", "A creature combining the features of a horse and a rooster.", 4, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 42, "Crocotta", "A legendary predator said to imitate human voices.", 4, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 43, "Spartos", "A warrior sprung from a dragon's tooth sown in the earth.", 4, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Humanoid },
            { 44, "Taraxippus", "A supernatural presence said to frighten horses at racecourses.", 4, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Spirit },
            { 45, "Siren", "A birdlike woman whose song lures sailors into danger.", 4, (int)ThreatLevel.High, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 46, "Lamia", "A supernatural predator from Greek tales of deception and terror.", 4, (int)ThreatLevel.High, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Fiend },
            { 47, "Cretan Bull", "The bull captured by Heracles during his seventh labor.", 4, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 48, "Stymphalian Bird", "A dangerous bird associated with metallic feathers.", 4, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },

            // Minimum level 7
            { 49, "Leontophonos", "A small legendary animal reputed to be lethal to lions.", 7, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 50, "Tarandos", "A legendary animal said to change the color of its coat.", 7, (int)ThreatLevel.Low, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 51, "Onocentaur", "A hybrid combining human and donkey anatomy.", 7, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 52, "Griffin", "A creature combining the body of a lion with the features of an eagle.", 7, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 53, "Ker", "A supernatural embodiment of violent death.", 7, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Spirit },
            { 54, "Basilisk", "A legendary serpent with deadly supernatural powers.", 7, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 55, "Catoblepas", "A beast with a heavy drooping head and a lethal gaze or breath.", 7, (int)ThreatLevel.High, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 56, "Ophiotaurus", "A creature with the forequarters of a bull and the tail of a serpent.", 7, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 57, "Nemean Lion", "The lion whose hide could withstand ordinary weapons.", 7, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 58, "Minotaur", "The bull-headed inhabitant of the Labyrinth.", 7, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },

            // Minimum level 10
            { 59, "Myrmex", "An enormous ant from Greek accounts of distant gold-bearing lands.", 10, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Arthropod },
            { 60, "Telchine", "A supernatural artisan associated with metalworking and sorcery.", 10, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Spirit },
            { 61, "Laestrygonian", "A giant from the hostile people encountered during the voyage of Odysseus.", 10, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Giant },
            { 62, "Teumessian Fox", "The legendary fox that could never be caught.", 10, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 63, "Cyclops", "A giant possessing a single eye.", 10, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Giant },
            { 64, "Manticore", "A legendary lionlike creature with a human face and a dangerous tail.", 10, (int)ThreatLevel.High, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 65, "Sphinx", "The winged monster associated with the riddles of Thebes.", 10, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 66, "Talos", "The bronze automaton that guarded Crete.", 10, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Construct },
            { 67, "Lernaean Hydra", "A many-headed serpent renowned for its regenerative powers.", 10, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Dragon },
            { 68, "Cerberus", "The three-headed hound guarding the entrance to the Underworld.", 10, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },

            // Minimum level 13
            { 69, "Dactyl", "A supernatural being associated with metalworking and magic.", 13, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Spirit },
            { 70, "Alastor", "An avenging spirit associated with blood guilt and retribution.", 13, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Spirit },
            { 71, "Gello", "A malevolent female spirit from Greek folklore.", 13, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Fiend },
            { 72, "Eurynomos", "An Underworld being associated with the decay of corpses.", 13, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Fiend },
            { 73, "Carcinus", "The giant crab that aided the Hydra against Heracles.", 13, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Arthropod },
            { 74, "Crommyonian Sow", "The dangerous sow slain by Theseus.", 13, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Beast },
            { 75, "Medusa", "The mortal Gorgon whose gaze could turn others to stone.", 13, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 76, "Python", "The serpentine monster associated with the sanctuary at Delphi.", 13, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Dragon },

            // Minimum level 16
            { 77, "Kakodaimon", "A malevolent supernatural spirit associated with harm and misfortune.", 16, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Fiend },
            { 78, "Philinnion", "A maiden who returned from death in a Greek tale of the supernatural.", 16, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Undead },
            { 79, "Khalkotauros", "A bronze fire-breathing bull associated with Aeetes.", 16, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Construct },
            { 80, "Dracaena", "A female serpentine monster of Greek mythology.", 16, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Dragon },
            { 81, "Geryon", "A giant commonly depicted with three bodies.", 16, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Giant },
            { 82, "Antaeus", "A giant whose strength depended on contact with the earth.", 16, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Giant },
            { 83, "Chimera", "A fire-breathing creature combining lion, goat and serpent features.", 16, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 84, "Campe", "A serpentine monster that guarded prisoners in Tartarus.", 16, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Dragon },
            
            //Boss Monster for level 15 availability
            { 85, "Echidna", "The serpent-bodied mother of numerous legendary monsters.", 15, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Magical, true, (int)MythosType.Olympian, (int)CreatureFamily.Dragon },

            // Minimum level 19
            { 86, "Skolopendra", "An enormous marine creature described with numerous limbs.", 19, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Olympian, (int)CreatureFamily.Monstrosity },
            { 87, "Ladon", "The dragon that guarded the golden apples of the Hesperides.", 19, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Dragon },
            { 88, "Typhon", "The monstrous adversary who challenged Zeus and the gods.", 19, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Hybrid, true, (int)MythosType.Olympian, (int)CreatureFamily.Giant },
        });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Restore the original definitions, without recreating removed runtime stat columns.
        migrationBuilder.Sql("""
            IF (SELECT COUNT(*) FROM dbo.Monsters WHERE Id BETWEEN 29 AND 88 AND IsCore = 1 AND Mythos = 4) <> 60
                THROW 51003, 'The Olympian seed pool no longer matches the expected ID range.', 1;
            IF EXISTS (SELECT 1 FROM dbo.Monsters WHERE Id BETWEEN 1 AND 28)
                THROW 51004, 'Original monster IDs are already occupied.', 1;
            IF EXISTS (SELECT 1 FROM dbo.Skills WHERE MonsterId BETWEEN 29 AND 88)
                OR EXISTS (SELECT 1 FROM dbo.Items WHERE MonsterId BETWEEN 29 AND 88)
                OR EXISTS (SELECT 1 FROM dbo.Monsters WHERE Id BETWEEN 29 AND 88 AND RoomId IS NOT NULL)
                THROW 51005, 'Olympian monsters have dependent data. Resolve these before rolling back.', 1;
            DELETE FROM dbo.Monsters WHERE Id BETWEEN 29 AND 88 AND IsCore = 1 AND Mythos = 4;
            """);

        migrationBuilder.InsertData(table: "Monsters", columns: Columns, values: new object[,]
        {
            { 1, "Goblin", "A small, quick creature with a mischievous streak and a crude blade.", 1, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 2, "Zombie", "A slow-moving undead with an insatiable hunger for flesh.", 1, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 3, "Skeleton", "A reanimated skeleton warrior wielding old weapons with eerie precision.", 1, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 4, "Tunnel Spider", "A venomous spider that ambushes prey from the dark tunnels it calls home.", 1, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 5, "Gnoll Scout", "A hyena-like humanoid that hunts in packs, using sharp weapons and speed.", 1, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 6, "Dire Wolf", "A large, feral wolf with fangs sharp enough to tear armor apart.", 1, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 7, "Swamp Rat", "A giant rat that thrives in filth and swamps, surprisingly aggressive.", 4, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 8, "Fire Beetle", "A beetle that glows with inner fire, sometimes igniting its foes.", 4, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 9, "Ghoul", "An undead that paralyzes with its claws and feasts on the living.", 4, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 10, "Banshee", "A wailing spirit that drains life and chills the soul with its voice.", 4, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 11, "Hellhound", "A blazing canine from the underworld that burns with infernal fire.", 4, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 12, "Harpy", "A winged predator with a hypnotic song and sharp talons.", 7, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 13, "Orc", "A brutal warrior driven by rage and brute strength.", 7, (int)ThreatLevel.Low, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 14, "Animated Armor", "An enchanted suit of armor that patrols ancient ruins.", 7, (int)ThreatLevel.Low, "Monster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 15, "Spectre", "An incorporeal ghost that saps life with every touch.", 7, (int)ThreatLevel.Medium, "Monster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 16, "Werewolf", "A savage beast cursed to transform under the moon and shred its prey.", 7, (int)ThreatLevel.High, "Monster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 17, "Tiger", "A fearsome predator with unmatched agility and power.", 1, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 18, "Apprentice", "A novice spellcaster with surprising command over magic.", 1, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 19, "Kappa", "A trickster water spirit known for its martial skill and cunning.", 1, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 20, "Sabretooth Tiger", "An ancient beast with long fangs and a thunderous roar.", 4, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 21, "Witch", "A cunning spellcaster with a deep knowledge of curses and illusions.", 4, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 22, "Tengu", "A mystical bird warrior that blends swordplay and magic.", 4, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 23, "Weretiger", "A deadly shapeshifter with the strength of a beast and the mind of a hunter.", 7, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 24, "Coven Leader", "The head of a sinister coven, weaving powerful spells with deadly grace.", 7, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 25, "Yuki Onna", "A chilling spirit of winter, freezing her victims with a mere glance.", 7, (int)ThreatLevel.Elite, "EliteMonster", (int)DamageType.Hybrid, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 26, "Shadowed Nogitsune", "A deceitful fox spirit cloaked in shadow and illusion.", 10, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Hybrid, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 27, "Ancient Lich", "A powerful undead sorcerer whose dark magic corrupts the air itself.", 10, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Magical, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
            { 28, "Elder Vampire", "An ancient predator who thrives on blood and rules the night.", 10, (int)ThreatLevel.Boss, "BossMonster", (int)DamageType.Martial, true, (int)MythosType.Primordial, (int)CreatureFamily.Unclassified },
        });
    }
}