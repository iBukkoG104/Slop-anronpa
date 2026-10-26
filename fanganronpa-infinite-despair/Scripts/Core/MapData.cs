using System.Collections.Generic;

namespace Fanganronpa.Core;

/// <summary>Una stanza. <see cref="Cols"/> e <see cref="Rows"/> sono la sua impronta nella griglia 6x N della pianta.</summary>
public sealed record Room(string Id, string Name, int Cols, int Rows, bool Elevator = false);

/// <summary>Un piano. <see cref="Tower"/> distingue la torre scolastica da quella dei dormitori.</summary>
public sealed class Floor
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Tower Tower { get; init; }
    public bool Unlocked { get; set; }
    public List<Room> Rooms { get; init; } = new();
}

public enum Tower { School, Dorm, Basement }

/// <summary>
/// La struttura dell'edificio. Le stanze sono <b>provvisorie</b>: servono a far funzionare
/// la pianta finché la suddivisione definitiva non è decisa. Il grafo di adiacenze
/// (quali stanze confinano, dove sono le scale) non è ancora modellato.
/// </summary>
public static class MapData
{
    /// <summary>I piani dal più alto al più basso, come appaiono nella sezione dell'edificio.</summary>
    public static List<Floor> BuildFloors() => new()
    {
        new Floor { Id = "scuola5", Name = "Scuola · 5°", Tower = Tower.School, Unlocked = false,
            Rooms = { new Room("x", "Non ancora sbloccato", 6, 2) } },

        new Floor { Id = "scuola4", Name = "Scuola · 4°", Tower = Tower.School, Unlocked = false,
            Rooms = { new Room("x", "Non ancora sbloccato", 6, 2) } },

        new Floor { Id = "scuola3", Name = "Scuola · 3°", Tower = Tower.School, Unlocked = true,
            Rooms = {
                new Room("palestra",   "Palestra",        4, 2),
                new Room("spogliatoi", "Spogliatoi",      2, 1),
                new Room("infermeria", "Infermeria",      2, 1),
                new Room("scherma",    "Aula di Scherma", 3, 1),
                new Room("corridoio3", "Corridoio",       3, 1),
            } },

        new Floor { Id = "scuola2", Name = "Scuola · 2°", Tower = Tower.School, Unlocked = true,
            Rooms = {
                new Room("biblioteca", "Biblioteca", 3, 2),
                new Room("aula2a",     "Aula 2-A",   3, 1),
                new Room("aula2b",     "Aula 2-B",   3, 1),
                new Room("corridoio2", "Corridoio",  4, 1),
                new Room("magazzino",  "Magazzino",  2, 1),
            } },

        new Floor { Id = "scuola1", Name = "Scuola · 1°", Tower = Tower.School, Unlocked = true,
            Rooms = {
                new Room("atrio",     "Atrio", 2, 2, Elevator: true),
                new Room("ingresso",  "Ingresso",         2, 1),
                new Room("mensa",     "Mensa",            2, 1),
                new Room("corrovest", "Corridoio Ovest",  2, 1),
                new Room("correst",   "Corridoio Est",    2, 1),
                new Room("aula1a",    "Aula 1-A",         2, 1),
                new Room("aula1b",    "Aula 1-B",         2, 1),
                new Room("salaprof",  "Sala Professori",  2, 1),
            } },

        new Floor { Id = "dorm2", Name = "Dormitori · 2°", Tower = Tower.Dorm, Unlocked = true,
            Rooms = {
                new Room("salacomune", "Sala Comune",   3, 2),
                new Room("camere811",  "Camere 8–11",   3, 1),
                new Room("camere1214", "Camere 12–14",  3, 1),
                new Room("bagni2",     "Bagni comuni",  6, 1),
            } },

        new Floor { Id = "dorm1", Name = "Dormitori · 1°", Tower = Tower.Dorm, Unlocked = true,
            Rooms = {
                new Room("atriodorm",  "Atrio Dormitori", 2, 1),
                new Room("camere14",   "Camere 1–4",      4, 1),
                new Room("lavanderia", "Lavanderia",      2, 1),
                new Room("camere57",   "Camere 5–7",      4, 1),
                new Room("bagni1",     "Bagni comuni",    6, 1),
            } },

        new Floor { Id = "basement", Name = "Basement", Tower = Tower.Basement, Unlocked = false,
            Rooms = {
                new Room("ascensore",  "Ascensore",         2, 1, Elevator: true),
                new Room("processo",   "Aula del Processo", 4, 2),
                new Room("corridoiob", "Corridoio",         2, 1),
            } },
    };
}
