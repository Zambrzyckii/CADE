import { Routes } from '@angular/router';

import { AgentsPage } from './agents/agents-page';
import { DecisionsPage } from './decisions/decisions-page';
import { NightPage } from './night/night-page';
import { NowPage } from './now/now-page';
import { RepositoriesPage } from './repositories/repositories-page';
import { RunPage } from './run/run-page';
import { SettingsPage } from './settings/settings-page';
import { StatisticsPage } from './statistics/statistics-page';
import { TaskPage } from './task/task-page';
import { TasksPage } from './tasks/tasks-page';

// Every page is in the one bundle. A page that stays open over a new publish could not load a part of it later.
export const routes: Routes = [
  { path: 'now', component: NowPage },
  { path: 'decisions', component: DecisionsPage },
  { path: 'agents', component: AgentsPage },
  { path: 'night', component: NightPage },
  { path: 'tasks', component: TasksPage },
  { path: 'tasks/:key', component: TaskPage },
  { path: 'repositories', component: RepositoriesPage },
  { path: 'runs/:id', component: RunPage },
  { path: 'statistics', pathMatch: 'full', redirectTo: 'statistics/week' },
  { path: 'statistics/:period', component: StatisticsPage },
  { path: 'settings', component: SettingsPage },
  { path: '**', redirectTo: 'now' },
];
