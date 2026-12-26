using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGameEntities.Models.Skills;

namespace ConsoleGame.Menus;

public class SkillMenu(
    IInputManager inputManager,
    IOutputManager outputManager,
    SkillManagement skillManagement, ISkillDao skillDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly SkillManagement _skillManagement = skillManagement ?? throw new ArgumentNullException(nameof(skillManagement));
    private readonly ISkillDao _skillDao = skillDao ?? throw new ArgumentNullException(nameof(skillDao));

    public void SkillMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Skill Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Browse Skills"
                                     + "\n2. Search by Name"
                                     + "\n3. Browse Unassigned Skills"
                                     + "\n4. Manage Skills"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(4, allowBack: true))
            {
                case 1:
                    BrowseSkills();
                    break;
                case 2:
                    SearchByName();
                    break;
                case 3:
                    BrowseUnassignedSkills();
                    break;
                case 4:
                    _skillManagement.Menu();
                    break;
                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }
    
    private void BrowseSkills()
    {
        DisplaySkills(_skillDao.GetAllSkills(), "All Skills");
    }

    private void BrowseUnassignedSkills()
    {
        DisplaySkills(_skillDao.GetUnassignedSkills(), "Unassigned Skills");
    }

    private void SearchByName()
    {
        var name = _inputManager.ReadOptionalString("Enter skill name to find", null);

        if (name == null)
        {
            _outputManager.WriteLine("Skill search cancelled.");
            return;
        }

        DisplaySkills(_skillDao.GetSkillsByName(name), $"Skills Matching [{name}]");
    }

    private void DisplaySkills(List<Skill> skills, string heading)
    {
        _outputManager.WriteLine($"\n=== {heading} ===", ConsoleColor.Cyan);

        if (skills.Count == 0)
        {
            _outputManager.WriteLine("No skills found.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine($"Skills found: {skills.Count}");

        _inputManager.Viewer(skills,
            ColorfulToStringHelper.SkillToString, "",
            ColorfulToStringHelper.GetSkillColor);
    }
}