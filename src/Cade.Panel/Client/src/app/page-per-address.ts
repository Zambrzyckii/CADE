import { Injectable } from '@angular/core';
import { ActivatedRouteSnapshot, BaseRouteReuseStrategy } from '@angular/router';

/**
 * A jump in the history from one task or run to another would otherwise keep the page and change only its address.
 * A new page starts its poll, its follow and its link back afresh, and holds nothing of the one before.
 */
@Injectable()
export class PagePerAddress extends BaseRouteReuseStrategy {
  override shouldReuseRoute(future: ActivatedRouteSnapshot, current: ActivatedRouteSnapshot): boolean {
    return (
      super.shouldReuseRoute(future, current) &&
      Object.keys(future.params).every(name => future.params[name] === current.params[name])
    );
  }
}
