## Purpose

Defines the automated checks a merge request into `main` must pass before it can merge, so that type errors, failing unit tests, and analyzer violations are caught in review instead of in production.

## ADDED Requirements

### Requirement: Frontend Verification Gate
The frontend verify job SHALL run lint, a type check covering all application source (components, pages, composables, utils, types), and the frontend unit test suite, and SHALL fail when any of them reports an error or a failing test. The type check SHALL NOT pass when it has checked zero source files.

#### Scenario: Type error in application code
- **WHEN** a merge request into `main` changes frontend code and any application source file contains a type error
- **THEN** the frontend verify job SHALL fail and report the file and line of the error

#### Scenario: Failing frontend unit test
- **WHEN** a merge request into `main` changes frontend code and any frontend unit test fails
- **THEN** the frontend verify job SHALL fail

#### Scenario: Clean frontend change
- **WHEN** a merge request into `main` changes frontend code with no lint errors, no type errors, and all unit tests passing
- **THEN** the frontend verify job SHALL pass

### Requirement: Backend Analyzer Gate
The backend verify job SHALL build every backend project with the team's recommended analyzer rule set enabled and SHALL fail on any analyzer or compiler warning that has not been explicitly suppressed. Every suppression SHALL be declared in version-controlled configuration with its scope (all code, tests only, or named folders) and a recorded reason.

#### Scenario: New analyzer violation in production code
- **WHEN** a merge request into `main` introduces backend production code that triggers an enabled analyzer rule
- **THEN** the backend verify job SHALL fail and report the rule identifier, file, and line

#### Scenario: Rule suppressed for tests only
- **WHEN** test code triggers a rule that is suppressed for test projects only
- **THEN** the backend verify job SHALL NOT fail for that rule, and the same rule in production code SHALL still fail the job

#### Scenario: Clean backend change
- **WHEN** a merge request into `main` changes backend code that produces no unsuppressed warnings and passes all tests
- **THEN** the backend verify job SHALL pass
