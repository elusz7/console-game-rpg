using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.EntityFrameworkCore;
using ConsoleGameEntities.Models.Skills;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Data
{
    public class GameContext : DbContext
    {
        public DbSet<Player> Players { get; set; } = null!;
        public DbSet<Monster> Monsters { get; set; } = null!;
        public DbSet<Skill> Skills { get; set; } = null!;
        public DbSet<Item> Items { get; set; } = null!;
        public DbSet<Inventory> Inventories { get; set; } = null!;
        public DbSet<Room> Rooms { get; set; } = null!;
        public DbSet<Archetype> Archetypes { get; set; } = null!;
        public DbSet<InventoryRune> InventoryRunes { get; set; } = null!;
        public DbSet<InventoryIngredient> InventoryIngredients { get; set; } = null!;
        public DbSet<Rune> Runes { get; set; } = null!;
        public DbSet<Ingredient> Ingredients { get; set; } = null!;
        public DbSet<Recipe> Recipes { get; set; } = null!;
        public DbSet<RecipeIngredient> RecipeIngredients { get; set; } = null!;
        public DbSet<MonsterDrop> MonsterDrops { get; set; } = null!;
        public DbSet<EquippedRune> EquippedRunes { get; set; } = null!;

        public GameContext(DbContextOptions<GameContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            //set up monsters
            modelBuilder.Entity<Monster>()
                .HasDiscriminator<string>(m => m.MonsterType)
                .HasValue<Monster>("Monster")
                .HasValue<EliteMonster>("EliteMonster")
                .HasValue<BossMonster>("BossMonster");

            modelBuilder.Entity<Monster>()
                .Property(m => m.Description)
                .IsRequired()
                .HasColumnName("Description");

            modelBuilder.Entity<Monster>()
                .HasOne(m => m.Treasure)
                .WithOne(i => i.Monster)
                .HasForeignKey<Item>(i => i.MonsterId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            //set up inventory      
            modelBuilder.Entity<Item>()
                .HasDiscriminator<string>(i => i.ItemType)
                .HasValue<Item>("Item")
                .HasValue<Weapon>("Weapon")
                .HasValue<Armor>("Armor")
                .HasValue<Valuable>("Valuable")
                .HasValue<Consumable>("Consumable");

            // Item definitions may be unowned, but physical items may have at most one owner.
            modelBuilder.Entity<Item>()
                .ToTable(t => t.HasCheckConstraint("CK_Item_AtMostOneOwner", "[InventoryId] IS NULL OR [MonsterId] IS NULL"));

            modelBuilder.Entity<Item>()
                .Property(i => i.Value)
                .HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Item>()
                .Property(i => i.Weight)
                .HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Weapon>()
                .Property<bool>("Equipped")
                .HasColumnName("Equipped");

            modelBuilder.Entity<Armor>()
                .Property<bool>("Equipped")
                .HasColumnName("Equipped");

            modelBuilder.Entity<Weapon>()
                .Property<bool>("Cursed")
                .HasColumnName("Cursed");

            modelBuilder.Entity<Armor>()
                .Property<bool>("Cursed")
                .HasColumnName("Cursed");

            modelBuilder.Entity<Inventory>()
                .Property(i => i.Capacity)
                .HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Inventory>()
                .Property(i => i.Gold)
                .HasColumnType("decimal(18,2)");

            // Keep persisted balances and capacity nonnegative.
            // Cast decimal values so SQLite's TEXT decimal storage is compared numerically.
            modelBuilder.Entity<Inventory>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_Inventory_Gold_Nonnegative", "CAST([Gold] AS decimal(18,2)) >= 0");
                t.HasCheckConstraint("CK_Inventory_Capacity_Nonnegative", "CAST([Capacity] AS decimal(18,2)) >= 0");
            });

            modelBuilder.Entity<Player>()
                .HasOne(p => p.Archetype)
                .WithMany()
                .HasForeignKey(p => p.ArchetypeId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Player>()
                .HasOne(p => p.Inventory)
                .WithOne(i => i.Player)
                .HasForeignKey<Inventory>(i => i.PlayerId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Player>()
                .HasOne(p => p.CurrentRoom)
                .WithMany()
                .HasForeignKey(p => p.RoomId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Monster>()
                .HasOne(m => m.Room)
                .WithMany(r => r.Monsters)
                .HasForeignKey(m => m.RoomId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Inventory>()
                .HasMany(i => i.Items)
                .WithOne(item => item.Inventory)
                .HasForeignKey(item => item.InventoryId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            // Configure persistent rune inventory.
            modelBuilder.Entity<InventoryRune>()
                .HasKey(ir => new { ir.InventoryId, ir.RuneId, ir.Tier });

            modelBuilder.Entity<InventoryRune>()
                .HasOne(ir => ir.Inventory)
                .WithMany(i => i.Runes)
                .HasForeignKey(ir => ir.InventoryId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<InventoryRune>()
                .HasOne(ir => ir.Rune)
                .WithMany()
                .HasForeignKey(ir => ir.RuneId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InventoryRune>()
                .Property(ir => ir.Quantity)
                .IsRequired();

            modelBuilder.Entity<InventoryRune>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_InventoryRune_Quantity_Positive", "[Quantity] > 0");
                t.HasCheckConstraint("CK_InventoryRune_Tier_Range", "[Tier] BETWEEN 1 AND 3");
            });

            // Configure persistent ingredient inventory.
            modelBuilder.Entity<InventoryIngredient>()
                .HasKey(ii => new { ii.InventoryId, ii.IngredientId });

            modelBuilder.Entity<InventoryIngredient>()
                .HasOne(ii => ii.Inventory)
                .WithMany(i => i.Ingredients)
                .HasForeignKey(ii => ii.InventoryId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<InventoryIngredient>()
                .HasOne(ii => ii.Ingredient)
                .WithMany()
                .HasForeignKey(ii => ii.IngredientId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InventoryIngredient>()
                .Property(ii => ii.Quantity)
                .IsRequired();

            modelBuilder.Entity<InventoryIngredient>()
                .ToTable(t => t.HasCheckConstraint("CK_InventoryIngredient_Quantity_Positive", "[Quantity] > 0"));

            // Configure rune inheritance.
            modelBuilder.Entity<Rune>()
                .HasDiscriminator<string>(r => r.RuneType)
                .HasValue<WeaponRune>("WeaponRune")
                .HasValue<ArmorRune>("ArmorRune");

            modelBuilder.Entity<Rune>()
                .Property(r => r.Name)
                .HasMaxLength(100)
                .IsRequired();

            modelBuilder.Entity<Rune>()
                .Property(r => r.RuneType)
                .HasMaxLength(32)
                .IsRequired();

            // Fusion and rune lookup identify a definition by type, element and rarity.
            modelBuilder.Entity<Rune>()
                .HasIndex(r => new { r.RuneType, r.Element, r.Rarity })
                .IsUnique();

            modelBuilder.Entity<Ingredient>()
                .Property(i => i.Name)
                .HasMaxLength(100)
                .IsRequired();

            // Transmutation identifies one essence per rarity; other components and
            // unclassified essence definitions are not constrained by this index.
            modelBuilder.Entity<Ingredient>()
                .HasIndex(i => i.EssenceRarity)
                .IsUnique()
                .HasFilter($"[ComponentType] = {(int)ComponentType.Essence} AND [EssenceRarity] IS NOT NULL");

            // Configure Recipe-to-Rune relationship.
            modelBuilder.Entity<Recipe>()
                .Property(r => r.Name)
                .HasMaxLength(100)
                .IsRequired();

            modelBuilder.Entity<Recipe>()
                .HasOne(r => r.Rune)
                .WithOne(r => r.Recipe)
                .HasForeignKey<Recipe>(r => r.RuneId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            // Configure RecipeIngredient relationships.
            modelBuilder.Entity<RecipeIngredient>()
                .HasOne(ri => ri.Recipe)
                .WithMany(r => r.Ingredients)
                .HasForeignKey(ri => ri.RecipeId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RecipeIngredient>()
                .HasOne(ri => ri.Ingredient)
                .WithMany()
                .HasForeignKey(ri => ri.IngredientId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RecipeIngredient>()
                .ToTable(t =>
                    t.HasCheckConstraint(
                        "CK_RecipeIngredient_Quantity_Positive",
                        "[Quantity] > 0"));

            // Prevent duplicate ingredient entries within a recipe.
            modelBuilder.Entity<RecipeIngredient>()
                .HasIndex(ri => new { ri.RecipeId, ri.IngredientId })
                .IsUnique();

            // Configure MonsterDrop composite key and ingredient relationship.
            modelBuilder.Entity<MonsterDrop>()
                .HasKey(md => new
                {
                    md.Element,
                    md.ThreatLevel,
                    md.IngredientId
                });

            modelBuilder.Entity<MonsterDrop>()
                .HasOne(md => md.Ingredient)
                .WithMany()
                .HasForeignKey(md => md.IngredientId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            // Configure drop rate precision.
            modelBuilder.Entity<MonsterDrop>()
                .Property(md => md.DropRate)
                .HasColumnType("decimal(5,2)");

            modelBuilder.Entity<MonsterDrop>()
                .ToTable(t => t.HasCheckConstraint(
                    "CK_MonsterDrop_DropRate_Range",
                    "[DropRate] >= 0 AND [DropRate] <= 100"));

            // Configure EquippedRune relationships
            modelBuilder.Entity<EquippedRune>()
                .HasOne(e => e.Armor)
                .WithOne(a => a.EquippedRune)
                .HasForeignKey<EquippedRune>(e => e.ArmorId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EquippedRune>()
                .HasOne(e => e.Weapon)
                .WithOne(w => w.EquippedRune)
                .HasForeignKey<EquippedRune>(e => e.WeaponId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EquippedRune>()
                .ToTable(t => t.HasCheckConstraint(
                    "CK_EquippedRune_OneOwner",
                    "(ArmorId IS NOT NULL AND WeaponId IS NULL) OR " +
                    "(ArmorId IS NULL AND WeaponId IS NOT NULL)"
                ));

            modelBuilder.Entity<EquippedRune>()
                .HasOne(e => e.InventoryRune)
                .WithMany(ir => ir.EquippedRunes)
                .HasForeignKey(e => new { e.InventoryId, e.RuneId, e.Tier })
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EquippedRune>()
                .HasIndex(e => new { e.InventoryId, e.RuneId, e.Tier });

            //configure room relationships
            var roomName = modelBuilder.Entity<Room>()
                .Property(r => r.Name)
                .IsRequired()
                .HasMaxLength(Room.MaxNameLength)
                .HasColumnName("Name");

            // Admin room lookup is case-insensitive. Match that rule in the unique index.
            if (Database.IsSqlServer())
                roomName.UseCollation("Latin1_General_100_CI_AS");
            else if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
                roomName.UseCollation("NOCASE");

            modelBuilder.Entity<Room>()
                .HasIndex(r => r.Name)
                .IsUnique();

            modelBuilder.Entity<Room>()
                .Property(r => r.Description)
                .IsRequired()
                .HasColumnName("Description");
            
            // Configure room inheritance.
            modelBuilder.Entity<Room>()
                .HasDiscriminator<string>(r => r.RoomType)
                .HasValue<Room>("Room")
                .HasValue<BossRoom>("BossRoom");

            modelBuilder.Entity<Room>()
                .Property(r => r.RoomType)
                .HasMaxLength(32)
                .IsRequired();

            modelBuilder.Entity<Room>()
                .HasOne(r => r.North)
                .WithMany()
                .HasForeignKey(r => r.NorthId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Room>()
                .HasOne(r => r.South)
                .WithMany()
                .HasForeignKey(r => r.SouthId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Room>()
                .HasOne(r => r.East)
                .WithMany()
                .HasForeignKey(r => r.EastId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Room>()
                .HasOne(r => r.West)
                .WithMany()
                .HasForeignKey(r => r.WestId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // Configure relationships

            modelBuilder.Entity<Skill>()
                .HasDiscriminator<string>(i => i.SkillType)
                .HasValue<MartialSkill>("MartialSkill")
                .HasValue<MagicSkill>("MagicSkill")
                .HasValue<SupportSkill>("SupportSkill")
                .HasValue<UltimateSkill>("UltimateSkill")
                .HasValue<BossSkill>("BossSkill");

            modelBuilder.Entity<Skill>()
                .HasOne(s => s.Archetype)
                .WithMany(a => a.Skills)
                .HasForeignKey(s => s.ArchetypeId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Skill>()
                .HasOne(s => s.Monster)
                .WithMany(m => m.Skills)
                .HasForeignKey(s => s.MonsterId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            // Skills can be unassigned or belong to one owner, never both.
            modelBuilder.Entity<Skill>()
                .ToTable(t => t.HasCheckConstraint("CK_Skill_AtMostOneOwner", "[ArchetypeId] IS NULL OR [MonsterId] IS NULL"));

            modelBuilder.Entity<Archetype>().Property(a => a.AttackBonus).HasPrecision(5, 2);
            modelBuilder.Entity<Archetype>().Property(a => a.MagicBonus).HasPrecision(5, 2);
            modelBuilder.Entity<Archetype>().Property(a => a.DefenseBonus).HasPrecision(5, 2);
            modelBuilder.Entity<Archetype>().Property(a => a.ResistanceBonus).HasPrecision(5, 2);
            modelBuilder.Entity<Archetype>().Property(a => a.Speed).HasPrecision(5, 2);

            modelBuilder.Entity<Archetype>()
                .Property("AttackMultiplier")
                .HasColumnType("decimal(3,2)");

            modelBuilder.Entity<Archetype>()
                .Property("MagicMultiplier")
                .HasColumnType("decimal(3,2)");

            modelBuilder.Entity<Archetype>()
                .Property("DefenseMultiplier")
                .HasColumnType("decimal(3,2)");

            modelBuilder.Entity<Archetype>()
                .Property("ResistanceMultiplier")
                .HasColumnType("decimal(3,2)");

            modelBuilder.Entity<Archetype>()
                .Property("SpeedMultiplier")
                .HasColumnType("decimal(3,2)");

            modelBuilder.Entity<Archetype>()
                .Property("ResourceMultiplier")
                .HasColumnType("decimal(3,2)");

            modelBuilder.Entity<Archetype>()
                .Property(a => a.RecoveryGrowth)
                .HasPrecision(5, 2);

            base.OnModelCreating(modelBuilder);
        }
    }
}