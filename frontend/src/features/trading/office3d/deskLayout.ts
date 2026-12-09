import type { CrewRobot } from './crewTypes';

export const DESKS_PER_PAGE = 6;
export const floorCrew = (robots: CrewRobot[], floor: number) => robots.filter(a => a.floor === floor)
  .sort((a, b) => Number(!!a.desk) - Number(!!b.desk) || a.id.localeCompare(b.id));
export const floorPages = (robots: CrewRobot[], floor: number) => Math.max(1, Math.ceil(floorCrew(robots, floor).length / DESKS_PER_PAGE));
export const agentPage = (robots: CrewRobot[], agent: CrewRobot) => Math.floor(floorCrew(robots, agent.floor).findIndex(a => a.id === agent.id) / DESKS_PER_PAGE);
export function visibleCrew(robots: CrewRobot[], pages: Record<number, number>) {
  return [...new Set(robots.map(a => a.floor))].sort((a, b) => a - b).flatMap(floor => {
    const members = floorCrew(robots, floor);
    const page = Math.max(0, Math.min(pages[floor] ?? 0, floorPages(robots, floor) - 1));
    return members.slice(page * DESKS_PER_PAGE, (page + 1) * DESKS_PER_PAGE).map((a, seat) => ({ ...a, seat: members.length > 1 ? seat : undefined }));
  });
}
