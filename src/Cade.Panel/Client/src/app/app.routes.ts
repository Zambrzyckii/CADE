import { Routes } from '@angular/router';

import { AgentsPage } from './agents/agents-page';
import { DecisionsPage } from './decisions/decisions-page';
import { NightPage } from './night/night-page';
import { NowPage } from './now/now-page';
import { RunPage } from './run/run-page';
import { TaskPage } from './task/task-page';
import { TasksPage } from './tasks/tasks-page';

// Every page is in the one bundle, because a page that stays open over a new publish could not load a part of it later.
export const routes: Routes = [
  { path: 'now', component: NowPage },
  { path: 'decisions', component: DecisionsPage },
  { path: 'agents', component: AgentsPage },
  { path: 'night', component: NightPage },
  { path: 'tasks', component: TasksPage },
  { path: 'tasks/:key', component: TaskPage },
  { path: 'runs/:id', component: RunPage },
  { path: '**', redirectTo: 'now' },
];
